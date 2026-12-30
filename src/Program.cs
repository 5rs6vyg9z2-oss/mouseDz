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
            try {
                var preferences=Preferences.Load();
                StartupEntry.ApplyAutomaticSetup(preferences,StartupEntry.Set,preferences.Save);
            } catch(Exception e) {MessageBox.Show("Não foi possível ativar a inicialização e reconexão automáticas: "+e.Message,"mouseDz");}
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
    [ThreadStatic] static byte[] readBuffer;
    public static Packet Read(BinaryReader r) {
        if(readBuffer==null)readBuffer=new byte[13];
        int offset=0;
        while(offset<13){int n=r.Read(readBuffer,offset,13-offset);if(n==0)throw new EndOfStreamException();offset+=n;}
        return new Packet(readBuffer[0],ReadInt(readBuffer,1),ReadInt(readBuffer,5),ReadInt(readBuffer,9));
    }
    static int ReadInt(byte[] b,int offset){return b[offset]|b[offset+1]<<8|b[offset+2]<<16|b[offset+3]<<24;}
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
    public string RemoteAddress {get;private set;}
    public string PeerFingerprint {get;private set;}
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
            RemoteAddress=((IPEndPoint)tcp.Client.RemoteEndPoint).Address.ToString();PeerFingerprint=Identity.Fingerprint(stream.RemoteCertificate);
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
sealed partial class MainForm : Form {
    const int Port=48765;
    readonly X509Certificate2 cert;
    readonly Preferences preferences;
    readonly InvitationTextBox invitation=new InvitationTextBox();
    readonly TextBox localInvite=new TextBox();
    readonly ComboBox side=new ComboBox();
    readonly Label status=new Label();
    readonly Button listen=new ThemedButton(), connect=new ThemedButton(), stop=new ThemedButton(), copy=new ThemedButton(), paste=new ThemedButton(), saveInvite=new ThemedButton(), importInvite=new ThemedButton();
    readonly CheckBox automatic=new CheckBox(), startup=new CheckBox();
    readonly NotifyIcon tray=new NotifyIcon();
    readonly InputBridge bridge;
    readonly System.Windows.Forms.Timer retry=new System.Windows.Forms.Timer();
    readonly UpdatePolling updatePolling;
    TcpListener listener;
    PeerDiscovery discovery;
    volatile TcpClient pendingSocket;
    volatile Connection session;
    Connection pendingConnection;
    readonly List<ConnectedComputer> computers = new List<ConnectedComputer>();

    sealed class ConnectedComputer {
        public readonly Connection Link;
        public readonly Invite Invite;
        public int Edge;

        public ConnectedComputer(Connection link, Invite invite, int edge) {
            Link = link;
            Invite = invite;
            Edge = edge;
        }

        public override string ToString() { return Invite.Name; }
    }
    readonly object gate=new object();
    volatile bool closing;
    volatile bool wantReconnect,connecting;
    bool receiveWanted;
    readonly HashSet<string> rejectedPeers=new HashSet<string>();
    int generation;
    string connectingInvite;
    bool clipboardReading;
    int clipboardGeneration;
    UpdatePackage pendingUpdate;
    bool applyingUpdate;
    readonly Label updateStatus=new Label();
    public MainForm(bool startHidden=false) {
        cert=Identity.Load();preferences=Preferences.Load();BuildInterface();
        updatePolling=new UpdatePolling(CheckUpdates);
        bridge=new InputBridge(p=>{var current=session;if(current!=null)current.Send(p);},SetStatus);
        dragDrop=new DragCoordinator(this,bridge,()=>sharing,()=>receiveFiles.Checked,text=>sharingStatus.Text=text);
        dragDrop.Changed+=RefreshSharing;
        side.SelectionChangeCommitted+=(s,e)=>{
            var selected = computers.Find(pc => pc.Link == session);
            Invite displayed;
            if (selected != null && (!Invite.TryParse(invitation.Text, out displayed)
                || displayed.Fingerprint != selected.Invite.Fingerprint)) return;
            if (selected != null) selected.Edge = bridge.Edge = side.SelectedIndex;
            preferences.Edge = side.SelectedIndex;
            SavePreferences();
        };
        listen.Click+=(s,e)=>StartListening();connect.Click+=(s,e)=>StartConnecting(false);stop.Click+=(s,e)=>Stop();
        copy.Click+=(s,e)=>CopyInvitation();
        paste.Click+=(s,e)=>PasteInvitation();
        invitation.PasteRequested+=PasteInvitation;
        KeyDown+=(s,e)=>{if((e.Control && e.KeyCode==Keys.V)||(e.Shift && e.KeyCode==Keys.Insert)){e.SuppressKeyPress=true;e.Handled=true;ShowPage(0);PasteInvitation();}else if(e.KeyCode==Keys.Enter && invitation.ContainsFocus){e.SuppressKeyPress=true;if(connect.Enabled)StartConnecting(false);else ValidateInvitation();}};
        invitation.Enter+=(s,e)=>{if(bridge.IsControlling)bridge.ReturnLocal();};
        invitation.TextChanged+=(s,e)=>{clipboardGeneration++;clipboardTimer.Stop();validationTimer.Stop();validationTimer.Start();};
        saveInvite.Click+=(s,e)=>SaveInvitation();importInvite.Click+=(s,e)=>OpenInvitation();
        automatic.CheckedChanged+=(s,e)=>{preferences.AutoReconnect=automatic.Checked;if(!automatic.Checked){wantReconnect=false;receiveWanted=false;}else{receiveWanted=preferences.ReceiveMode;Invite known;wantReconnect=!receiveWanted && Invite.TryParse(preferences.LastInvite,out known);}SavePreferences();};
        var menu=new ContextMenuStrip();menu.Items.Add("Abrir",null,(s,e)=>{Show();WindowState=FormWindowState.Normal;Activate();});
        menu.Items.Add("Devolver controle",null,(s,e)=>bridge.ReturnLocal());menu.Items.Add("Sair",null,(s,e)=>Close());
        tray.Icon=Icon;tray.Text="mouseDz";tray.ContextMenuStrip=menu;tray.Visible=true;
        tray.DoubleClick+=(s,e)=>{Show();WindowState=FormWindowState.Normal;};
        Resize+=(s,e)=>{if(WindowState==FormWindowState.Minimized)Hide();};
        retry.Interval=10000;retry.Tick+=(s,e)=>{ApplyPendingUpdate();if(receiveWanted && automatic.Checked && session==null && listener==null)StartListening(true);else if(wantReconnect && !connecting && automatic.Checked && session==null && pendingSocket==null && listener==null)StartConnecting(true);};retry.Start();
        Shown+=(s,e)=>{Updater.MarkReady();updatePolling.Start();if(preferences.AutoReconnect){if(preferences.ReceiveMode)StartListening();else if(!string.IsNullOrEmpty(preferences.LastInvite))StartConnecting(false);}if(startHidden && ((preferences.ReceiveMode && preferences.TrustedFingerprints.Count>0)||!string.IsNullOrEmpty(preferences.LastInvite)))Hide();};
        FormClosing+=(s,e)=>Cleanup();
    }
    void Cleanup(){if(closing)return;closing=true;if(dragDrop!=null)dragDrop.Dispose();if(updatePolling!=null)updatePolling.Dispose();retry.Dispose();shareRetryTimer.Dispose();shareClipboardTimer.Dispose();remoteClipboardTimer.Dispose();clipboardMonitorTimer.Dispose();validationTimer.Dispose();clipboardTimer.Dispose();tooltips.Dispose();if(bridge!=null){Stop();bridge.Dispose();}tray.Dispose();if(cert!=null)cert.Dispose();}
    protected override void Dispose(bool disposing){if(disposing)Cleanup();base.Dispose(disposing);}
    void CheckUpdates() {
        if (closing || applyingUpdate || !updatePolling.CanCheck) return;
        if (pendingUpdate != null) { ApplyPendingUpdate(); return; }
        Updater.Check(text => UI(() => updateStatus.Text = text), package => UI(() => {
            if (closing) return;
            updatePolling.PackageFound();
            pendingUpdate = package;
            updateStatus.Text = "Versão " + package.Version + " pronta. Aguardando o controle ficar livre para instalar.";
            ApplyPendingUpdate();
        }), (failed, blockedUntil) => UI(() => {
            if (!closing) updatePolling.Schedule(failed, blockedUntil);
        }));
    }
    void ApplyPendingUpdate(){if(pendingUpdate==null||applyingUpdate||bridge.IsControlling||(sharing!=null&&sharing.Busy)||(dragDrop!=null&&dragDrop.Busy))return;try{Updater.Install(pendingUpdate);applyingUpdate=true;Close();}catch(Exception e){pendingUpdate=null;updateStatus.Text="Não foi possível instalar: "+e.Message;}}
    void UI(Action action){if(closing||IsDisposed)return;try{BeginInvoke(action);}catch(InvalidOperationException){}}
    void SetStatus(string text){UI(()=>{status.Text=text;tooltips.SetToolTip(status,text);});}
    void SavePreferences(){try{preferences.Save();}catch(Exception e){SetStatus("Não foi possível salvar as preferências: "+e.Message);}}
    void Busy(bool value){invitation.Enabled=paste.Enabled=importInvite.Enabled=true;side.Enabled=true;listen.Enabled=listener==null;copy.Enabled=saveInvite.Enabled=listener!=null;receiverSummary.Text=listener!=null?"Convite pronto. Copie ou salve para enviar ao outro PC.":session!=null?"Este PC controla outro computador. Gere um convite para trocar para o modo receber.":"Gere um convite neste computador para começar.";ValidateInvitation();}
    void PasteInvitation(){ShowPage(0);if(clipboardReading){invitationHint.Text="Lendo a área de transferência… Você também pode abrir o arquivo do convite.";return;}clipboardGeneration++;clipboardAttempts=0;clipboardTimer.Stop();ReadClipboard();}
    void ReadClipboard(){
        if(closing||clipboardReading)return;clipboardReading=true;int request=clipboardGeneration;
        var worker=new Thread(()=>{
            string text=null;Exception error=null;try{text=InvitationClipboard.Read(Clipboard.GetDataObject());}catch(Exception e){error=e;}
            UI(()=>{
                clipboardReading=false;if(request!=clipboardGeneration)return;
                if(error is ExternalException){if(++clipboardAttempts<5){invitationHint.Text="Aguardando a área de transferência…";clipboardTimer.Start();}else{invitationHint.Text="A área de transferência está ocupada. Tente novamente ou abra o arquivo do convite.";invitationHint.ForeColor=Theme.Violet;}return;}
                if(error!=null){invitationHint.Text=error.Message;invitationHint.ForeColor=Theme.Error;return;}
                if(string.IsNullOrWhiteSpace(text)){invitationHint.Text="A área de transferência deste PC está vazia. Envie o convite do outro PC por mensagem ou abra o arquivo .mouseDz.";invitationHint.ForeColor=Theme.Violet;invitation.Focus();return;}
                ApplyInvitation(text);
            });
        });worker.IsBackground=true;worker.SetApartmentState(ApartmentState.STA);worker.Start();
    }
    void CopyInvitation(){if(string.IsNullOrEmpty(localInvite.Text)){SetStatus("Gere o convite antes de copiar.");return;}try{Clipboard.SetDataObject(localInvite.Text,true,5,80);SetStatus("Convite copiado. Envie ao outro PC por mensagem ou arquivo.");}catch(ExternalException){SetStatus("Não foi possível copiar agora. Use Salvar arquivo para compartilhar o convite.");}}
    void ApplyInvitation(string text){
        ShowPage(0);clipboardGeneration++;validationTimer.Stop();clipboardTimer.Stop();
        Invite parsed;string raw=text??"";
        invitation.Text=Invite.TryParse(raw,out parsed)?parsed.Encode():raw.Substring(0,Math.Min(raw.Length,8192));
        invitation.Focus();invitation.SelectionStart=invitation.TextLength;ValidateInvitation();
        if(raw.Length>8192){invitationHint.Text="O texto foi limitado a 8192 caracteres. Copie somente o convite completo.";invitationHint.ForeColor=Theme.Error;connect.Enabled=false;}
    }
    void ValidateInvitation(){
        validationTimer.Stop();Invite parsed;
        var current = session;
        bool connected = current != null && current.WasAuthenticated;
        Invite pending;
        Invite.TryParse(connectingInvite, out pending);
        connect.Text = connecting ? "Conectando…" : connected && listener == null ? "Conectar outro PC" : "Conectar";
        connect.Enabled = false;
        stop.Enabled = listener != null || current != null || connecting;
        stop.Text = computers.Count > 1 ? "Desconectar todos" : "Desconectar";

        if (connecting && pending != null) {
            invitationHint.Text = "Conectando a " + pending.Name + "…";
            invitationHint.ForeColor = Theme.Muted;
        } else if (string.IsNullOrWhiteSpace(invitation.Text)) {
            invitationHint.Text = "Cole o convite ou abra o arquivo recebido.";
            invitationHint.ForeColor = Theme.Muted;
        } else if (!Invite.TryParse(invitation.Text, out parsed)) {
            invitationHint.Text = "Convite inválido. Copie o convite inteiro no outro PC.";
            invitationHint.ForeColor = Theme.Error;
        } else if (parsed.Fingerprint == Identity.Fingerprint(cert)) {
            invitationHint.Text = "Este convite é deste PC. Cole o convite do outro computador.";
            invitationHint.ForeColor = Theme.Error;
        } else if (computers.Exists(pc => pc.Invite.Fingerprint == parsed.Fingerprint)) {
            invitationHint.Text = parsed.Name + " já está conectado. Cole outro convite para adicionar um PC.";
            invitationHint.ForeColor = Theme.Green;
        } else {
            invitationHint.Text = "Convite de " + parsed.Name + " pronto.";
            invitationHint.ForeColor = Theme.Green;
            connect.Enabled = true;
        }
    }
    void RefreshConnectedComputers() {
        var selected = computers.Find(pc => pc.Link == session);
        connectedComputers.BeginUpdate();
        try {
            connectedComputers.Items.Clear();
            foreach (var pc in computers) connectedComputers.Items.Add(pc);
            connectedComputers.SelectedItem = selected;
        } finally { connectedComputers.EndUpdate(); }
        connectedLabel.Visible = selected != null;
        connectedLabel.Text = selected == null ? "" : computers.Count == 1
            ? "PC conectado: " + selected.Invite.Name
            : computers.Count + " PCs conectados · escolha qual controlar";
        connectedComputers.Visible = computers.Count > 1;
    }
    void SelectComputer() {
        var selected = connectedComputers.SelectedItem as ConnectedComputer;
        if (selected == null || selected.Link == session) return;
        if (bridge.IsControlling || (sharing != null && sharing.Busy) || (dragDrop != null && dragDrop.Busy)) {
            RefreshConnectedComputers();
            SetStatus("Volte ao controle local e conclua as transferências antes de trocar de PC.");
            return;
        }
        ActivateComputer(selected);
    }
    void ActivateComputer(ConnectedComputer pc) {
        lock (gate) {
            bridge.Reset();
            session = pc.Link;
            bridge.Edge = pc.Edge;
            bridge.Ready = true;
        }
        side.SelectedIndex = pc.Edge;
        preferences.Edge = pc.Edge;
        preferences.LastInvite = pc.Invite.Encode();
        SavePreferences();
        StartSharing(pc.Link, false);
        RefreshConnectedComputers();
        SetStatus("PC selecionado: " + pc.Invite.Name + ". Mova o mouse até a borda escolhida.");
    }
    void SaveInvitation(){using(var dialog=new SaveFileDialog{Filter="Convite mouseDz (*.mouseDz)|*.mouseDz",FileName=Environment.MachineName+".mouseDz"}){if(dialog.ShowDialog(this)!=DialogResult.OK)return;try{File.WriteAllText(dialog.FileName,localInvite.Text);SetStatus("Convite salvo. Leve o arquivo ao outro PC e use Abrir arquivo.");}catch(Exception e){SetStatus("Não foi possível salvar: "+e.Message);}}}
    void OpenInvitation(){clipboardGeneration++;clipboardTimer.Stop();using(var dialog=new OpenFileDialog{Filter="Convite mouseDz (*.mouseDz;*.txt)|*.mouseDz;*.txt|Todos os arquivos (*.*)|*.*"}){if(dialog.ShowDialog(this)!=DialogResult.OK)return;try{if(new FileInfo(dialog.FileName).Length>8192)throw new IOException("Arquivo maior que um convite válido.");ApplyInvitation(File.ReadAllText(dialog.FileName));}catch(Exception e){SetStatus("Não foi possível abrir: "+e.Message);}}}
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
        if(bridge.IsControlling){SetStatus("Use Ctrl+Alt+F12 antes de trocar o modo de conexão.");return;}
        if(!reconnect)rejectedPeers.Clear();
        Stop();receiveWanted=true;preferences.ReceiveMode=true;preferences.AutoReconnect=automatic.Checked;SavePreferences();
        try{
            string[] addresses=Invite.LocalAddresses();
            if(addresses.Length==0){SetStatus("Nenhuma rede IPv4 ativa. Conecte este PC ao Wi-Fi ou cabo e tente novamente.");return;}
            listener=new TcpListener(IPAddress.Any,Port);listener.Start(2);
            try{discovery=new PeerDiscovery(Identity.Fingerprint(cert));}catch(SocketException){}
            localInvite.Text=new Invite{Name=Environment.MachineName,Addresses=addresses,Fingerprint=Identity.Fingerprint(cert)}.Encode();
            preferences.ReceiveMode=true;preferences.AutoReconnect=automatic.Checked;SavePreferences();Busy(true);
            SetStatus("Pronto para receber. Copie o convite para o outro PC. IPs: "+string.Join(", ",addresses));
            var active=listener;int run=generation;
            new Thread(()=>{
                while(!closing){
                    try{var tcp=active.AcceptTcpClient();lock(gate){if(run!=generation||session!=null){tcp.Close();continue;}AttachReceiver(tcp,run);}}
                    catch(SocketException){break;}catch(ObjectDisposedException){break;}
                }
            }){IsBackground=true}.Start();
        }catch(SocketException e){Stop();receiveWanted=automatic.Checked;SetStatus(e.SocketErrorCode==SocketError.AddressAlreadyInUse?"A porta 48765 já está em uso. Feche outra cópia do mouseDz ou outro programa que use essa porta.":"Não foi possível receber: "+e.Message);}
         catch(Exception e){Stop();receiveWanted=automatic.Checked;SetStatus("Não foi possível preparar a conexão: "+e.Message);}
    }
    void StartConnecting(bool reconnect){
        if(bridge.IsControlling){SetStatus("Use Ctrl+Alt+F12 antes de trocar a conexão.");return;}
        Invite invite;
        if(!Invite.TryParse(reconnect?preferences.LastInvite:invitation.Text,out invite)){if(!reconnect)MessageBox.Show(this,"No outro computador, clique Receber neste PC e Copiar convite. Cole o convite inteiro aqui.","Convite necessário");wantReconnect=false;return;}
        if(invite.Fingerprint==Identity.Fingerprint(cert)){SetStatus("Este convite é deste PC. Use o convite gerado no OUTRO computador.");wantReconnect=false;return;}
        if (connecting || computers.Exists(pc => pc.Invite.Fingerprint == invite.Fingerprint)) return;
        if (listener != null) Stop();
        int edge = side.SelectedIndex;
        connecting=true;connectingInvite=invite.Encode();int run=generation;Busy(true);wantReconnect=automatic.Checked;
        SetStatus("Procurando "+invite.Name+". No primeiro acesso, confirme a solicitação no outro PC.");
        new Thread(()=>{
            string error="";
            var targets=new List<string>();IPAddress found=PeerDiscovery.Find(invite.Fingerprint,()=>closing||run!=generation);if(found!=null)targets.Add(found.ToString());foreach(string known in invite.ConnectionTargets())if(!targets.Contains(known))targets.Add(known);
            foreach(string host in targets){
                if(closing||run!=generation)return;
                var tcp=new TcpClient();
                lock(gate){if(run!=generation){tcp.Close();return;}pendingSocket=tcp;}
                try{
                    var wait=tcp.BeginConnect(host,Port,null,null);
                    using(wait.AsyncWaitHandle){if(!wait.AsyncWaitHandle.WaitOne(2500))throw new IOException("Tempo limite.");tcp.EndConnect(wait);}
                    lock(gate){if(run!=generation){tcp.Close();return;}pendingSocket=null;AttachComputer(tcp,invite,edge,run);}return;
                }catch(Exception e){error=e.Message;tcp.Close();lock(gate){if(pendingSocket==tcp)pendingSocket=null;}}
            }
            UI(()=>{if(run!=generation)return;connecting=false;connectingInvite=null;Busy(false);status.Text="Não foi possível encontrar "+invite.Name+". Verifique a rede e se Receber controle está ativo no outro PC. Detalhe: "+error;});
        }){IsBackground=true}.Start();
    }
    void AttachComputer(TcpClient tcp, Invite invite, int edge, int run) {
        var link = new Connection(tcp, cert, invite.Fingerprint, false, null);
        pendingConnection = link;
        link.Authenticated += () => UI(() => {
            lock (gate) {
                if (run != generation || pendingConnection != link) return;
                pendingConnection = null;
            }
            connecting = false;
            connectingInvite = null;
            var pc = new ConnectedComputer(link, invite.RememberVerified(link.RemoteAddress), edge);
            computers.Add(pc);
            preferences.ReceiveMode = false;
            preferences.AutoReconnect = automatic.Checked;
            if (session == null) ActivateComputer(pc);
            else {
                RefreshConnectedComputers();
                SetStatus(invite.Name + " conectado. Escolha na lista qual PC vai controlar.");
            }
            ValidateInvitation();
        });
        link.Received += packet => {
            if (packet.Type == 0) return;
            lock (gate) {
                if (session == link) bridge.Receive(packet, false);
            }
        };
        link.Closed += () => UI(() => {
            if (run != generation) return;
            lock (gate) {
                if (pendingConnection == link) {
                    pendingConnection = null;
                    connecting = false;
                    connectingInvite = null;
                }
            }
            var pc = computers.Find(item => item.Link == link);
            if (pc != null) computers.Remove(pc);
            if (session == link) {
                lock (gate) {
                    bridge.Reset();
                    session = null;
                }
                if (computers.Count > 0) ActivateComputer(computers[0]);
                else { StopSharing(); RefreshSharing(); }
            }
            RefreshConnectedComputers();
            ValidateInvitation();
            if (session == null || pc == null) {
                SetStatus(link.IdentityRejected
                    ? "A identidade de " + invite.Name + " não corresponde ao convite."
                    : "Conexão com " + invite.Name + " encerrada. " + link.LastError);
            }
        });
        link.Start();
    }
    void AttachReceiver(TcpClient tcp,int run){
        string remoteAddress=Convert.ToString(tcp.Client.RemoteEndPoint);
        var c=new Connection(tcp,cert,"",true,certificate=>Authorize(certificate,remoteAddress));session=c;
        c.Status+=text=>{if(run==generation)SetStatus(text);};
        c.Authenticated+=()=>UI(()=>{if(run!=generation||session!=c)return;preferences.ReceiveMode=true;preferences.AutoReconnect=automatic.Checked;SavePreferences();ValidateInvitation();StartSharing(c,true);});
        c.Received+=p=>bridge.Receive(p,true);
        c.Closed+=()=>{
            lock(gate){if(session!=c)return;session=null;bridge.Reset();}
            UI(()=>{if(run!=generation || session!=null)return;StopSharing();RefreshSharing();Busy(false);status.Text=string.IsNullOrEmpty(c.LastError)?"Desconectado. Aguardando outro PC.":c.LastError;});
        };
        c.Start();
    }
    void Stop(){
        Interlocked.Increment(ref generation);StopSharing();wantReconnect=false;connecting=false;receiveWanted=false;connectingInvite=null;bridge.Reset();
        if(discovery!=null){discovery.Dispose();discovery=null;}
        if(listener!=null){listener.Stop();listener=null;}
        lock (gate) {
            if (pendingSocket != null) { pendingSocket.Close(); pendingSocket = null; }
            if (pendingConnection != null) { pendingConnection.Dispose(); pendingConnection = null; }
            var current = session;
            session = null;
            if (current != null) current.Dispose();
            foreach (var pc in computers) pc.Link.Dispose();
            computers.Clear();
        }
        if (!closing) { RefreshConnectedComputers(); Busy(false); }
        SetStatus("Desconectado. Controle local restaurado.");
    }
}
}
