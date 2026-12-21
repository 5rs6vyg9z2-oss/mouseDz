using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Windows.Forms;

namespace MouseDz {
static class Program {
    [STAThread] static void Main(string[] args) {
        if (args.Length > 0 && args[0] == "--self-test") { Tests.Run(); return; }
        bool owner;
        using (var mutex = new Mutex(true, "Local\\mouseDz.Desktop", out owner)) {
            if (!owner) { MessageBox.Show("O mouseDz já está aberto."); return; }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try { Application.Run(new MainForm()); }
            catch (Exception e) { MessageBox.Show(e.Message, "mouseDz"); }
        }
    }
}
static class Identity {
    public static string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "mouseDz");
    public static X509Certificate2 Load() {
        Directory.CreateDirectory(Folder);
        string path = Path.Combine(Folder, "identity.dpapi");
        if (!File.Exists(path)) {
            using (var rsa = RSA.Create(2048)) {
                var request = new CertificateRequest("CN=mouseDz", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                using (var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(5))) {
                    byte[] data = ProtectedData.Protect(cert.Export(X509ContentType.Pfx, ""), null, DataProtectionScope.CurrentUser);
                    string temp = path + ".tmp";
                    File.WriteAllBytes(temp, data); File.Move(temp, path);
                }
            }
        }
        return new X509Certificate2(ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser), "", X509KeyStorageFlags.UserKeySet);
    }
    public static string Fingerprint(X509Certificate cert) {
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(cert.GetRawCertData())).Replace("-", "");
    }
    public static string Normalize(string code) { return (code ?? "").Replace(" ", "").Replace("-", "").Replace(":", "").Trim().ToUpperInvariant(); }
    public static bool Valid(string code) {
        if (code.Length != 64) return false;
        foreach (char c in code) if (!Uri.IsHexDigit(c)) return false;
        return true;
    }
    public static bool Matches(X509Certificate cert, string expected) {
        return cert != null && Valid(expected) && Fingerprint(cert) == expected;
    }
}
struct Packet {
    public byte Type; public int A, B, C;
    public Packet(byte type, int a, int b, int c) { Type=type; A=a; B=b; C=c; }
    public void Write(BinaryWriter w) { w.Write(Type); w.Write(A); w.Write(B); w.Write(C); w.Flush(); }
    public static Packet Read(BinaryReader r) { return new Packet(r.ReadByte(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32()); }
    public bool Valid() {
        switch(Type) {
            case 0: case 6: return A==0 && B==0 && C==0;
            case 1: return Math.Abs((long)A)<=32767 && Math.Abs((long)B)<=32767 && C==0;
            case 2: return A>=1 && A<=5 && (B==0 || B==1) && C==0;
            case 3: return Math.Abs((long)A)<=12000 && (B==0 || B==1) && C==0;
            case 4: return A>=1 && A<=254 && (B==0 || B==1) && (C==0 || C==1);
            case 5: return (A==0 || A==1) && B>=0 && B<=10000 && C==1;
            default: return false;
        }
    }
}
sealed class Connection : IDisposable {
    readonly TcpClient tcp;
    readonly X509Certificate2 cert;
    readonly string expected;
    readonly bool server;
    SslStream stream;
    readonly BlockingCollection<Packet> queue = new BlockingCollection<Packet>(1024);
    int stopped;
    public event Action<Packet> Received;
    public event Action Closed;
    public event Action<string> Status;
    public Connection(TcpClient tcp, X509Certificate2 cert, string expected, bool server) { this.tcp=tcp; this.cert=cert; this.expected=expected; this.server=server; }
    public void Start() { new Thread(Run) { IsBackground=true }.Start(); }
    void Run() {
        try {
            tcp.NoDelay=true;
            tcp.ReceiveTimeout=10000; tcp.SendTimeout=5000;
            stream=new SslStream(tcp.GetStream(), false, (s,c,chain,errors)=>Identity.Matches(c,expected));
            stream.ReadTimeout=10000; stream.WriteTimeout=5000;
            if(server) stream.AuthenticateAsServer(cert,true,SslProtocols.Tls12,false);
            else stream.AuthenticateAsClient("mouseDz",new X509CertificateCollection(new[]{cert}),SslProtocols.Tls12,false);
            if(Volatile.Read(ref stopped)!=0) return;
            if(Status!=null) Status("Conectado com identidade verificada. Ctrl+Alt+F12 devolve o controle.");
            new Thread(WriteLoop) { IsBackground=true }.Start();
            using(var reader=new BinaryReader(stream)) {
                while(Volatile.Read(ref stopped)==0) {
                    Packet p=Packet.Read(reader);
                    if(!p.Valid()) throw new IOException("Mensagem inválida; conexão encerrada.");
                    if(Received!=null) Received(p);
                }
            }
        } catch(Exception e) { if(Volatile.Read(ref stopped)==0 && Status!=null) Status("Conexão encerrada: "+e.Message); }
        finally { Dispose(); }
    }
    void WriteLoop() {
        try {
            using(var writer=new BinaryWriter(stream)) while(Volatile.Read(ref stopped)==0) {
                Packet p;
                if(!queue.TryTake(out p,1000)) p=new Packet(0,0,0,0);
                p.Write(writer);
            }
        } catch(Exception e) { if(Volatile.Read(ref stopped)==0 && Status!=null) Status("Falha ao enviar: "+e.Message); Dispose(); }
    }
    public void Send(Packet p) {
        if(Volatile.Read(ref stopped)==0 && !queue.TryAdd(p)) Dispose();
    }
    public void Dispose() {
        if(Interlocked.Exchange(ref stopped,1)!=0) return;
        try { tcp.Close(); } catch { }
        if(Closed!=null) Closed();
    }
}
sealed class MainForm : Form {
    const int Port=48765;
    readonly X509Certificate2 cert;
    readonly TextBox peer=new TextBox(), address=new TextBox();
    readonly ComboBox side=new ComboBox();
    readonly Label status=new Label();
    readonly Button listen=new Button(), connect=new Button(), stop=new Button();
    readonly NotifyIcon tray=new NotifyIcon();
    readonly InputBridge bridge;
    TcpListener listener;
    volatile Connection session;
    readonly object gate=new object();
    volatile bool closing;
    string expected;
    public MainForm() {
        Text="mouseDz · teste 0.1.0"; ClientSize=new Size(660,490); MinimumSize=new Size(676,529);
        StartPosition=FormStartPosition.CenterScreen;
        Font=new Font("Segoe UI",10); BackColor=Color.FromArgb(24,27,35); ForeColor=Color.WhiteSmoke;
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        cert=Identity.Load();
        var layout=new TableLayoutPanel { Dock=DockStyle.Fill, Padding=new Padding(20), ColumnCount=1, RowCount=10 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        layout.Controls.Add(new Label { Text="mouseDz  |  Um mouse entre seus computadores", AutoSize=true, Font=new Font(Font,FontStyle.Bold) });
        layout.Controls.Add(new Label { Text="1. Troque os códigos entre os dois PCs por um canal de confiança.", AutoSize=true });
        var local=new TextBox { Text=Identity.Fingerprint(cert), ReadOnly=true, Dock=DockStyle.Fill };
        var codes=new TableLayoutPanel { Dock=DockStyle.Top, AutoSize=true, ColumnCount=2 };
        codes.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));codes.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,85));
        codes.Controls.Add(local); var copy=new Button { Text="Copiar", Dock=DockStyle.Fill }; copy.Click+=(s,e)=>Clipboard.SetText(local.Text); codes.Controls.Add(copy); layout.Controls.Add(codes);
        layout.Controls.Add(new Label { Text="Código do OUTRO computador (64 caracteres):", AutoSize=true });
        peer.Dock=DockStyle.Fill; layout.Controls.Add(peer);
        layout.Controls.Add(new Label { Text="2. No PC que receberá o controle, clique em Receber. No principal, informe o IP dele.", AutoSize=true, MaximumSize=new Size(610,0) });
        var row=new FlowLayoutPanel { AutoSize=true, Dock=DockStyle.Top }; address.Width=230;address.Text="192.168.1.10";
        side.DropDownStyle=ComboBoxStyle.DropDownList;side.Items.AddRange(new object[]{"Outro PC à direita","Outro PC à esquerda"});side.SelectedIndex=0;side.Width=195;
        row.Controls.Add(address); row.Controls.Add(side); layout.Controls.Add(row);
        var buttons=new FlowLayoutPanel { AutoSize=true, Dock=DockStyle.Top };
        listen.Text="Receber neste PC";connect.Text="Conectar e controlar";stop.Text="Desconectar";
        foreach(var b in new[]{listen,connect,stop}) { b.AutoSize=true;b.FlatStyle=FlatStyle.Flat;buttons.Controls.Add(b); }
        layout.Controls.Add(buttons);
        status.Text="Pronto. Use a mesma rede local. Porta TCP 48765.";status.AutoSize=true;status.MaximumSize=new Size(610,0);layout.Controls.Add(status);
        layout.Controls.Add(new Label { Text="3. Após conectar, atravesse a borda escolhida. Volte pela borda do outro PC ou use Ctrl+Alt+F12.\nVersão inicial: mouse + teclado; sem área de transferência. Controle de janelas de administrador e tela de bloqueio não está incluído.",AutoSize=true,MaximumSize=new Size(610,0),ForeColor=Color.LightGray });
        Controls.Add(layout);
        bridge=new InputBridge(p=> { var current=session; if(current!=null) current.Send(p); }, SetStatus);
        listen.Click+=(s,e)=>StartListening();connect.Click+=(s,e)=>StartConnecting();stop.Click+=(s,e)=>Stop();
        var menu=new ContextMenuStrip();menu.Items.Add("Abrir",null,(s,e)=>{Show();WindowState=FormWindowState.Normal;Activate();});
        menu.Items.Add("Devolver controle",null,(s,e)=>bridge.ReturnLocal());menu.Items.Add("Sair",null,(s,e)=>Close());
        tray.Icon=Icon;tray.Text="mouseDz";tray.ContextMenuStrip=menu;tray.Visible=true;
        tray.DoubleClick+=(s,e)=>{Show();WindowState=FormWindowState.Normal;};
        Resize+=(s,e)=>{if(WindowState==FormWindowState.Minimized) Hide();};
        FormClosing+=(s,e)=>{closing=true;Stop();bridge.Dispose();tray.Dispose();cert.Dispose();};
    }
    void SetStatus(string text) { if(closing || IsDisposed) return; try { BeginInvoke((Action)(()=>status.Text=text)); } catch(InvalidOperationException){} }
    bool Prepare() {
        expected=Identity.Normalize(peer.Text);
        if(!Identity.Valid(expected) || expected==Identity.Fingerprint(cert)) { MessageBox.Show("Cole o código de 64 caracteres do outro PC.","mouseDz");return false; }
        Stop();return true;
    }
    void Busy(bool value) { peer.Enabled=address.Enabled=side.Enabled=listen.Enabled=connect.Enabled=!value; }
    void StartListening() {
        if(!Prepare()) return;
        try {
            listener=new TcpListener(IPAddress.Any,Port);listener.Start(2);Busy(true);
            var active=listener;string pinned=expected;
            SetStatus("Aguardando o outro PC na porta 48765. IPs: "+LocalAddresses());
            new Thread(()=> {
                while(!closing) {
                    try {
                        var tcp=active.AcceptTcpClient();
                        lock(gate) { if(session!=null){tcp.Close();continue;} Attach(tcp,true,pinned); }
                    } catch(SocketException){break;} catch(ObjectDisposedException){break;}
                }
            }) { IsBackground=true }.Start();
        } catch(Exception e) { Stop();SetStatus(e.Message); }
    }
    static string LocalAddresses() {
        var result=new List<string>();foreach(var ip in Dns.GetHostAddresses(Dns.GetHostName())) if(ip.AddressFamily==AddressFamily.InterNetwork) result.Add(ip.ToString());return string.Join(", ",result);
    }
    void StartConnecting() {
        if(!Prepare()) return;
        string host=address.Text.Trim();
        if(host.Length==0){MessageBox.Show("Informe o IP do outro PC.");return;}
        bridge.Edge=side.SelectedIndex;Busy(true);SetStatus("Conectando...");string pinned=expected;
        // Retain the pending socket so Disconnect can cancel an in-progress connect.
        var tcp=new TcpClient();
        lock(gate) { Attach(tcp,false,pinned,false); }
        var pending=session;
        new Thread(()=> {
            try {
                var wait=tcp.BeginConnect(host,Port,null,null);
                using(wait.AsyncWaitHandle) {if(!wait.AsyncWaitHandle.WaitOne(5000)) throw new IOException("Tempo limite de conexão.");tcp.EndConnect(wait);}
                lock(gate) if(session==pending) pending.Start();
            } catch(Exception e){pending.Dispose();SetStatus(e.Message);}
        }) {IsBackground=true}.Start();
    }
    void Attach(TcpClient tcp,bool server,string pin,bool start=true) {
        var c=new Connection(tcp,cert,pin,server);session=c;
        c.Status+=text=> { SetStatus(text); if(text.StartsWith("Conectado")) bridge.Ready=!server; };
        c.Received+=p=>bridge.Receive(p,server);
        c.Closed+=()=> {
            lock(gate) { if(session!=c) return;session=null;bridge.Reset(); }
            SetStatus(listener!=null ? "Desconectado. Aguardando reconexão." : "Desconectado.");
            if(!closing) try {BeginInvoke((Action)(()=>{if(listener==null) Busy(false);}));} catch(InvalidOperationException){}
        };
        if(start)c.Start();
    }
    void Stop() {
        bridge.Reset();
        if(listener!=null){listener.Stop();listener=null;}
        lock(gate){if(session!=null){var c=session;session=null;c.Dispose();}}
        if(!closing)Busy(false);
        SetStatus("Desconectado. Controle local restaurado.");
    }
}
}
