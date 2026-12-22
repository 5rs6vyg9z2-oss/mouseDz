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
        if(args.Length==1 && args[0]=="--enable-startup"){StartupEntry.Set(true);var p=Preferences.Load();p.AutoReconnect=true;p.Save();return;}
        if(Updater.HandleArguments(args))return;
        bool owner;
        using (var mutex = new Mutex(true, "Local\\mouseDz.Desktop", out owner)) {
            if (!owner) { if(Array.IndexOf(args,"--startup")<0)MessageBox.Show("O mouseDz já está aberto."); return; }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try { Application.Run(new MainForm(Array.IndexOf(args,"--startup")>=0)); }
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
    public void Encode(byte[] buffer,int offset){buffer[offset]=Type;WriteInt(buffer,offset+1,A);WriteInt(buffer,offset+5,B);WriteInt(buffer,offset+9,C);}
    static void WriteInt(byte[] buffer,int offset,int value){for(int i=0;i<4;i++)buffer[offset+i]=(byte)(value>>(8*i));}
    public void Write(BinaryWriter w) {var bytes=new byte[13];Encode(bytes,0);w.Write(bytes);w.Flush();}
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
    readonly Func<X509Certificate,bool> authorize;
    public string LastError {get; private set;}
    public bool WasAuthenticated {get; private set;}
    public bool IdentityRejected {get; private set;}
    SslStream stream;
    readonly PacketQueue queue = new PacketQueue();
    int stopped;
    public event Action<Packet> Received;
    public event Action Closed;
    public event Action Authenticated;
    public event Action<string> Status;
    public Connection(TcpClient tcp, X509Certificate2 cert, string expected, bool server, Func<X509Certificate,bool> authorize=null) { this.tcp=tcp; this.cert=cert; this.expected=expected; this.server=server; this.authorize=authorize; }
    public void Start() { new Thread(Run) { IsBackground=true }.Start(); }
    bool ValidatePeer(X509Certificate peer){bool allowed=Identity.Matches(peer,expected) || (server && peer!=null && authorize!=null && authorize(peer));if(!allowed)IdentityRejected=true;return allowed;}
    void Run() {
        try {
            tcp.NoDelay=true;
            tcp.ReceiveTimeout=10000; tcp.SendTimeout=5000;
            stream=new SslStream(tcp.GetStream(), false, (s,c,chain,errors)=>ValidatePeer(c));
            stream.ReadTimeout=60000; stream.WriteTimeout=5000;
            if(server) stream.AuthenticateAsServer(cert,true,SslProtocols.Tls12,false);
            else stream.AuthenticateAsClient("mouseDz",new X509CertificateCollection(new[]{cert}),SslProtocols.Tls12,false);
            if(Volatile.Read(ref stopped)!=0) return;
            stream.ReadTimeout=10000;
            WasAuthenticated=true;
            if(Authenticated!=null) Authenticated();
            if(Status!=null) Status("Conectado. Atravesse a borda escolhida para controlar o outro PC.");
            new Thread(WriteLoop) { IsBackground=true }.Start();
            using(var reader=new BinaryReader(stream)) {
                while(Volatile.Read(ref stopped)==0) {
                    Packet p=Packet.Read(reader);
                    if(!p.Valid()) throw new IOException("Mensagem inválida; conexão encerrada.");
                    if(Received!=null) Received(p);
                }
            }
        } catch(Exception e) { if(Volatile.Read(ref stopped)==0 && Status!=null) Status(LastError="Conexão encerrada: "+e.Message); }
        finally { Dispose(); }
    }
    void WriteLoop() {
        try {
            byte[] buffer=new byte[13*32];
            while(Volatile.Read(ref stopped)==0) {
                Packet p;if(!queue.Take(out p,1000))p=new Packet(0,0,0,0);
                if(Volatile.Read(ref stopped)!=0)break;
                p.Encode(buffer,0);int count=1;
                while(count<32 && queue.Take(out p,0)){p.Encode(buffer,count*13);count++;}
                stream.Write(buffer,0,count*13);
            }
        } catch(Exception e) { if(Volatile.Read(ref stopped)==0 && Status!=null) Status(LastError="Falha ao enviar: "+e.Message); Dispose(); }
    }
    public void Send(Packet p) {
        if(Volatile.Read(ref stopped)==0 && !queue.Add(p)) Dispose();
    }
    public void Dispose() {
        if(Interlocked.Exchange(ref stopped,1)!=0) return;
        queue.Close();
        try { tcp.Close(); } catch { }
        if(Closed!=null) Closed();
    }
}
sealed class MainForm : Form {
    const int Port=48765;
    readonly X509Certificate2 cert;
    readonly Preferences preferences;
    readonly TextBox invitation=new TextBox(), localInvite=new TextBox();
    readonly ComboBox side=new ComboBox();
    readonly Label status=new Label();
    readonly Button listen=new Button(), connect=new Button(), stop=new Button(), copy=new Button(), paste=new Button(), saveInvite=new Button(), importInvite=new Button();
    readonly CheckBox automatic=new CheckBox(), startup=new CheckBox();
    readonly NotifyIcon tray=new NotifyIcon();
    readonly InputBridge bridge;
    readonly System.Windows.Forms.Timer retry=new System.Windows.Forms.Timer();
    TcpListener listener;
    volatile TcpClient pendingSocket;
    volatile Connection session;
    readonly object gate=new object();
    volatile bool closing;
    volatile bool wantReconnect;
    bool receiveWanted;
    readonly HashSet<string> rejectedPeers=new HashSet<string>();
    int generation;
    UpdatePackage pendingUpdate;
    bool applyingUpdate;
    readonly Label updateStatus=new Label();
    public MainForm(bool startHidden=false) {
        Text="mouseDz · teste 0.2.3";ClientSize=new Size(720,550);MinimumSize=new Size(736,589);
        StartPosition=FormStartPosition.CenterScreen;Font=new Font("Segoe UI",10);
        BackColor=Color.FromArgb(24,27,35);ForeColor=Color.WhiteSmoke;
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        cert=Identity.Load();preferences=Preferences.Load();
        var panel=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(20)};
        panel.Controls.Add(new Label{Text="mouseDz | Conecte seus computadores",AutoSize=true,Font=new Font(Font.FontFamily,15,FontStyle.Bold)});
        panel.Controls.Add(Description("NO COMPUTADOR QUE RECEBERÁ O CONTROLE",true));
        listen.Text="1. Receber neste PC";copy.Text="2. Copiar convite";
        saveInvite.Text="Salvar convite em arquivo";panel.Controls.Add(Buttons(listen,copy,saveInvite));copy.Enabled=saveInvite.Enabled=false;
        localInvite.ReadOnly=true;localInvite.Width=650;panel.Controls.Add(localInvite);
        panel.Controls.Add(Description("Envie o convite ao computador principal por um canal de confiança. Confirme o primeiro acesso nesta janela.",false));
        panel.Controls.Add(Description("COLE ABAIXO O CONVITE DO OUTRO COMPUTADOR",true));
        invitation.Width=650;invitation.MaxLength=8192;invitation.ShortcutsEnabled=true;invitation.Text=preferences.LastInvite??"";panel.Controls.Add(invitation);
        paste.Text="Colar convite";connect.Text="Conectar";stop.Text="Desconectar";
        side.DropDownStyle=ComboBoxStyle.DropDownList;side.Items.AddRange(new object[]{"Outro PC à direita","Outro PC à esquerda"});side.SelectedIndex=preferences.Edge;side.Width=190;
        importInvite.Text="Abrir convite";var controls=Buttons(paste,importInvite,connect,stop);controls.Controls.Add(side);panel.Controls.Add(controls);
        automatic.Text="Lembrar e reconectar automaticamente";automatic.AutoSize=true;automatic.Checked=preferences.AutoReconnect;panel.Controls.Add(automatic);
        startup.Text="Iniciar com o Windows (após entrar na conta)";startup.AutoSize=true;
        try{startup.Checked=StartupEntry.Enabled;}catch{}
        panel.Controls.Add(startup);
        startup.Click+=(s,e)=>{try{StartupEntry.Set(startup.Checked);if(startup.Checked)automatic.Checked=true;SetStatus(startup.Checked?"Inicialização com o Windows ativada. O pareamento salvo será retomado automaticamente.":"Inicialização com o Windows desativada.");}catch(Exception error){try{startup.Checked=StartupEntry.Enabled;}catch{startup.Checked=false;}MessageBox.Show(this,error.Message,"Não foi possível alterar a inicialização");}};
        var forget=new Button{Text="Esquecer computadores autorizados",AutoSize=true,FlatStyle=FlatStyle.Flat};panel.Controls.Add(forget);
        forget.Click+=(s,e)=>{if(MessageBox.Show(this,"Desconectar e remover os computadores lembrados? Novos acessos precisarão de autorização.","mouseDz",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes){Stop();preferences.TrustedFingerprints.Clear();preferences.LastInvite="";invitation.Clear();automatic.Checked=false;SavePreferences();SetStatus("Autorizações removidas. Gere um novo convite para parear novamente.");}};
        status.Text="Escolha Receber neste PC ou cole o convite do outro computador.";status.AutoSize=true;status.MaximumSize=new Size(650,0);status.Margin=new Padding(3,15,3,10);panel.Controls.Add(status);
        panel.Controls.Add(Description("Ctrl + Alt + F12 devolve o controle local. Após conectar, atravesse a borda escolhida.\nUse a mesma rede. Se o Windows pedir acesso, permita somente na rede privada confiável. Ambos os PCs precisam da versão 0.2.0 para o novo pareamento.",false));
        var checkUpdate=new Button{Text="Buscar atualizações",AutoSize=true,FlatStyle=FlatStyle.Flat};panel.Controls.Add(checkUpdate);
        updateStatus.AutoSize=true;updateStatus.MaximumSize=new Size(650,0);panel.Controls.Add(updateStatus);
        checkUpdate.Click+=(s,e)=>CheckUpdates();
        Controls.Add(panel);
        bridge=new InputBridge(p=>{var current=session;if(current!=null)current.Send(p);},SetStatus);
        listen.Click+=(s,e)=>StartListening();connect.Click+=(s,e)=>StartConnecting(false);stop.Click+=(s,e)=>Stop();
        copy.Click+=(s,e)=>{try{Clipboard.SetText(localInvite.Text);SetStatus("Convite copiado. Cole no mouseDz do outro PC e clique Conectar.");}catch(ExternalException){SetStatus("A área de transferência está ocupada. Selecione o convite e copie com Ctrl+C.");}};
        paste.Click+=(s,e)=>PasteInvitation();
        invitation.KeyDown+=(s,e)=>{if((e.Control && e.KeyCode==Keys.V)||(e.Shift && e.KeyCode==Keys.Insert)){e.SuppressKeyPress=true;e.Handled=true;PasteInvitation();}};
        invitation.TextChanged+=(s,e)=>{if(listener!=null || pendingSocket!=null || session!=null){if(!bridge.IsControlling){Stop();SetStatus("Modo receber encerrado. Cole o convite do outro PC e clique Conectar.");}}};
        saveInvite.Click+=(s,e)=>SaveInvitation();importInvite.Click+=(s,e)=>OpenInvitation();
        automatic.CheckedChanged+=(s,e)=>{preferences.AutoReconnect=automatic.Checked;if(!automatic.Checked){wantReconnect=false;receiveWanted=false;}else{receiveWanted=preferences.ReceiveMode;Invite known;wantReconnect=!receiveWanted && Invite.TryParse(preferences.LastInvite,out known);}SavePreferences();};
        var menu=new ContextMenuStrip();menu.Items.Add("Abrir",null,(s,e)=>{Show();WindowState=FormWindowState.Normal;Activate();});
        menu.Items.Add("Devolver controle",null,(s,e)=>bridge.ReturnLocal());menu.Items.Add("Sair",null,(s,e)=>Close());
        tray.Icon=Icon;tray.Text="mouseDz";tray.ContextMenuStrip=menu;tray.Visible=true;
        tray.DoubleClick+=(s,e)=>{Show();WindowState=FormWindowState.Normal;};
        Resize+=(s,e)=>{if(WindowState==FormWindowState.Minimized)Hide();};
        retry.Interval=10000;retry.Tick+=(s,e)=>{ApplyPendingUpdate();if(receiveWanted && automatic.Checked && session==null && listener==null)StartListening(true);else if(wantReconnect && automatic.Checked && session==null && pendingSocket==null && listener==null)StartConnecting(true);};retry.Start();
        Shown+=(s,e)=>{Updater.MarkReady();CheckUpdates();if(preferences.AutoReconnect){if(preferences.ReceiveMode)StartListening();else if(!string.IsNullOrEmpty(preferences.LastInvite))StartConnecting(false);}if(startHidden && ((preferences.ReceiveMode && preferences.TrustedFingerprints.Count>0)||!string.IsNullOrEmpty(preferences.LastInvite)))Hide();};
        FormClosing+=(s,e)=>{closing=true;retry.Dispose();Stop();bridge.Dispose();tray.Dispose();cert.Dispose();};
    }
    protected override void Dispose(bool disposing){if(disposing && !closing){closing=true;retry.Dispose();if(bridge!=null){Stop();bridge.Dispose();}tray.Dispose();if(cert!=null)cert.Dispose();}base.Dispose(disposing);}
    void CheckUpdates(){if(pendingUpdate!=null){ApplyPendingUpdate();return;}Updater.Check(text=>UI(()=>updateStatus.Text=text),package=>UI(()=>{pendingUpdate=package;updateStatus.Text="Versão "+package.Version+" pronta. Aguardando o controle ficar livre para instalar.";ApplyPendingUpdate();}));}
    void ApplyPendingUpdate(){if(pendingUpdate==null||applyingUpdate||bridge.IsControlling)return;try{Updater.Install(pendingUpdate);applyingUpdate=true;Close();}catch(Exception e){pendingUpdate=null;updateStatus.Text="Não foi possível instalar: "+e.Message;}}
    Label Description(string text,bool bold){return new Label{Text=text,AutoSize=true,MaximumSize=new Size(650,0),Margin=new Padding(3,14,3,5),Font=new Font(Font,bold?FontStyle.Bold:FontStyle.Regular),ForeColor=bold?Color.WhiteSmoke:Color.LightGray};}
    FlowLayoutPanel Buttons(params Button[] buttons){var p=new FlowLayoutPanel{AutoSize=true,MaximumSize=new Size(660,0)};foreach(var b in buttons){b.AutoSize=true;b.FlatStyle=FlatStyle.Flat;p.Controls.Add(b);}return p;}
    void UI(Action action){if(closing||IsDisposed)return;try{BeginInvoke(action);}catch(InvalidOperationException){}}
    void SetStatus(string text){UI(()=>status.Text=text);}
    void SavePreferences(){try{preferences.Save();}catch(Exception e){SetStatus("Conexão disponível, mas não foi possível salvar as preferências: "+e.Message);}}
    void Busy(bool value){side.Enabled=listen.Enabled=connect.Enabled=!value;invitation.Enabled=paste.Enabled=importInvite.Enabled=true;copy.Enabled=saveInvite.Enabled=listener!=null;}
    void PasteInvitation(){
        try{string text=Clipboard.GetText(TextDataFormat.UnicodeText);if(string.IsNullOrWhiteSpace(text))text=Clipboard.GetText(TextDataFormat.Text);if(string.IsNullOrWhiteSpace(text)){SetStatus("Não há texto na área de transferência deste PC. Envie o convite do outro computador por mensagem ou use Abrir convite.");return;}ApplyInvitation(text);}
        catch(ExternalException){SetStatus("A área de transferência está ocupada. Copie novamente e tente Colar convite, ou use Abrir convite.");}
    }
    void ApplyInvitation(string text){
        if(bridge.IsControlling){SetStatus("Use Ctrl+Alt+F12 antes de trocar o convite.");return;}
        Invite parsed;if(!Invite.TryParse(text,out parsed)){SetStatus("O texto não contém um convite válido. No OUTRO PC, use Receber neste PC → Copiar convite e envie o texto completo, que começa com mouseDz://.");invitation.Focus();return;}
        if(parsed.Fingerprint==Identity.Fingerprint(cert)){SetStatus("Este convite é deste PC. Copie o convite do OUTRO computador.");invitation.Focus();return;}
        Stop();invitation.Text=parsed.Encode();invitation.Focus();invitation.SelectionStart=invitation.TextLength;SetStatus("Convite de "+parsed.Name+" carregado. Escolha o lado e clique Conectar.");
    }
    void SaveInvitation(){using(var dialog=new SaveFileDialog{Filter="Convite mouseDz (*.mouseDz)|*.mouseDz",FileName=Environment.MachineName+".mouseDz"}){if(dialog.ShowDialog(this)!=DialogResult.OK)return;try{File.WriteAllText(dialog.FileName,localInvite.Text);SetStatus("Convite salvo. Leve o arquivo ao outro PC e use Abrir convite.");}catch(Exception e){SetStatus("Não foi possível salvar: "+e.Message);}}}
    void OpenInvitation(){using(var dialog=new OpenFileDialog{Filter="Convite mouseDz (*.mouseDz;*.txt)|*.mouseDz;*.txt|Todos os arquivos (*.*)|*.*"}){if(dialog.ShowDialog(this)!=DialogResult.OK)return;try{if(new FileInfo(dialog.FileName).Length>8192)throw new IOException("Arquivo maior que um convite válido.");ApplyInvitation(File.ReadAllText(dialog.FileName));}catch(Exception e){SetStatus("Não foi possível abrir: "+e.Message);}}}
    bool Authorize(X509Certificate remote,string remoteAddress){
        if(closing||remote==null)return false;
        string fingerprint=Identity.Fingerprint(remote);if(fingerprint==Identity.Fingerprint(cert))return false;
        try{return (bool)Invoke((Func<bool>)(()=>{
            if(closing)return false;
            if(preferences.TrustedFingerprints.Contains(fingerprint))return true;
            if(rejectedPeers.Contains(fingerprint))return false;
            Show();WindowState=FormWindowState.Normal;Activate();
            var answer=MessageBox.Show(this,"O computador "+remoteAddress+" quer controlar este PC.\n\nPermita somente se você acabou de iniciar essa conexão no outro computador. Ele ficará lembrado para os próximos acessos enquanto Receber estiver ativo.\n\nIdentidade: "+fingerprint,"Autorizar computador — mouseDz",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2);
            if(answer!=DialogResult.Yes){rejectedPeers.Add(fingerprint);return false;}
            if(preferences.TrustedFingerprints.Count>=32)preferences.TrustedFingerprints.RemoveAt(0);
            preferences.TrustedFingerprints.Add(fingerprint);SavePreferences();return true;
        }));}catch(InvalidOperationException){return false;}
    }
    void StartListening(bool reconnect=false){
        if(!reconnect)rejectedPeers.Clear();
        Stop();receiveWanted=true;preferences.ReceiveMode=true;preferences.AutoReconnect=automatic.Checked;SavePreferences();
        try{
            string[] addresses=Invite.LocalAddresses();
            if(addresses.Length==0){SetStatus("Nenhuma rede IPv4 ativa. Conecte este PC ao Wi-Fi ou cabo e tente novamente.");return;}
            listener=new TcpListener(IPAddress.Any,Port);listener.Start(2);
            localInvite.Text=new Invite{Name=Environment.MachineName,Addresses=addresses,Fingerprint=Identity.Fingerprint(cert)}.Encode();
            preferences.ReceiveMode=true;preferences.AutoReconnect=automatic.Checked;SavePreferences();Busy(true);
            SetStatus("Pronto para receber. Copie o convite para o outro PC. IPs: "+string.Join(", ",addresses));
            var active=listener;int run=generation;
            new Thread(()=>{
                while(!closing){
                    try{var tcp=active.AcceptTcpClient();lock(gate){if(run!=generation||session!=null){tcp.Close();continue;}Attach(tcp,true,"",null,run);}}
                    catch(SocketException){break;}catch(ObjectDisposedException){break;}
                }
            }){IsBackground=true}.Start();
        }catch(SocketException e){Stop();receiveWanted=automatic.Checked;SetStatus(e.SocketErrorCode==SocketError.AddressAlreadyInUse?"A porta 48765 já está em uso. Feche outra cópia do mouseDz ou outro programa que use essa porta.":"Não foi possível receber: "+e.Message);}
         catch(Exception e){Stop();receiveWanted=automatic.Checked;SetStatus("Não foi possível preparar a conexão: "+e.Message);}
    }
    void StartConnecting(bool reconnect){
        Invite invite;
        if(!Invite.TryParse(invitation.Text,out invite)){if(!reconnect)MessageBox.Show(this,"No outro computador, clique Receber neste PC e Copiar convite. Cole o convite inteiro aqui.","Convite necessário");wantReconnect=false;return;}
        if(invite.Fingerprint==Identity.Fingerprint(cert)){SetStatus("Este convite é deste PC. Use o convite gerado no OUTRO computador.");wantReconnect=false;return;}
        Stop();int run=generation;bridge.Edge=side.SelectedIndex;Busy(true);wantReconnect=automatic.Checked;
        SetStatus("Procurando "+invite.Name+". No primeiro acesso, confirme a solicitação no outro PC.");
        new Thread(()=>{
            string error="";
            foreach(string host in invite.ConnectionTargets()){
                if(closing||run!=generation)return;
                var tcp=new TcpClient();
                lock(gate){if(run!=generation){tcp.Close();return;}pendingSocket=tcp;}
                try{
                    var wait=tcp.BeginConnect(host,Port,null,null);
                    using(wait.AsyncWaitHandle){if(!wait.AsyncWaitHandle.WaitOne(2500))throw new IOException("Tempo limite.");tcp.EndConnect(wait);}
                    lock(gate){if(run!=generation){tcp.Close();return;}pendingSocket=null;Attach(tcp,false,invite.Fingerprint,invite,run);}return;
                }catch(Exception e){error=e.Message;tcp.Close();lock(gate){if(pendingSocket==tcp)pendingSocket=null;}}
            }
            UI(()=>{if(run!=generation)return;Busy(false);status.Text="Não foi possível encontrar "+invite.Name+". Verifique: Receber ativo no outro PC, mesma rede e permissão do firewall em rede privada. Se o IP mudou, gere um novo convite. Detalhe: "+error;});
        }){IsBackground=true}.Start();
    }
    void Attach(TcpClient tcp,bool server,string pin,Invite invite,int run){
        string remoteAddress=Convert.ToString(tcp.Client.RemoteEndPoint);
        var c=new Connection(tcp,cert,pin,server,server?(Func<X509Certificate,bool>)(certificate=>Authorize(certificate,remoteAddress)):null);session=c;
        c.Status+=text=>{if(run==generation)SetStatus(text);};
        c.Authenticated+=()=>{if(run!=generation)return;bridge.Ready=!server;UI(()=>{if(run!=generation)return;preferences.ReceiveMode=server;preferences.Edge=side.SelectedIndex;preferences.AutoReconnect=automatic.Checked;if(invite!=null)preferences.LastInvite=invite.Encode();SavePreferences();});};
        c.Received+=p=>bridge.Receive(p,server);
        c.Closed+=()=>{
            lock(gate){if(session!=c)return;session=null;bridge.Reset();}
            UI(()=>{if(run!=generation)return;if(!server && c.IdentityRejected)wantReconnect=false;if(listener==null)Busy(false);status.Text=string.IsNullOrEmpty(c.LastError)?(listener!=null?"Desconectado. Aguardando o computador pareado.":"Desconectado."):c.LastError+" Confira o convite e a autorização no outro PC.";});
        };
        c.Start();
    }
    void Stop(){
        Interlocked.Increment(ref generation);wantReconnect=false;receiveWanted=false;bridge.Reset();
        if(listener!=null){listener.Stop();listener=null;}
        lock(gate){if(pendingSocket!=null){pendingSocket.Close();pendingSocket=null;}if(session!=null){var c=session;session=null;c.Dispose();}}
        if(!closing)Busy(false);SetStatus("Desconectado. Controle local restaurado.");
    }
}
}
