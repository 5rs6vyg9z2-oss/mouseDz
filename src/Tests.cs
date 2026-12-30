using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
namespace MouseDz {
static class Tests {
    static int checks;
    static void Check(bool ok,string name){if(!ok)throw new Exception("FAIL: "+name);checks++;}
    internal static X509Certificate2 Certificate(){using(var rsa=RSA.Create(2048)){var r=new CertificateRequest("CN=mouseDz test",rsa,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);using(var c=r.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1),DateTimeOffset.UtcNow.AddDays(2)))return new X509Certificate2(c.Export(X509ContentType.Pfx,""),"",X509KeyStorageFlags.UserKeySet);}}
    static void Network(bool correctPin, bool firstPair=false, bool allowPair=true) {
        using(var a=Certificate())using(var b=Certificate())using(var got=new ManualResetEvent(false)) {
            var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
            var outgoing=new TcpClient();outgoing.Connect(IPAddress.Loopback,((IPEndPoint)listener.LocalEndpoint).Port);
            var incoming=listener.AcceptTcpClient();listener.Stop();
            string log="";
            int approvals=0;
            using(var server=new Connection(incoming,b,firstPair?"":Identity.Fingerprint(a),true,c=>{approvals++;return allowPair && Identity.Matches(c,Identity.Fingerprint(a));}))
            using(var client=new Connection(outgoing,a,correctPin?Identity.Fingerprint(b):new string('0',64),false)) {
                server.Received+=p=>{if(p.Type==5 && p.B==4000)got.Set();};
                server.Status+=s=>{log+=s+"\n";};client.Status+=s=>{log+=s+"\n";};
                client.Status+=s=>{if(s.StartsWith("Conectado"))client.Send(new Packet(5,0,4000,1));};
                server.Start();client.Start();
                bool expected=correctPin && (!firstPair || allowPair);
                Check(got.WaitOne(expected?8000:2000)==expected,"TLS mutual pin / invitation approval: "+log);
                if(firstPair)Check(approvals==1,"first access asks for approval");
            }
        }
    }
    static Connection ConnectTestComputer(MainForm form, X509Certificate2 serverCert, string name, int edge) {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try {
            var outgoing = new TcpClient();
            outgoing.Connect((IPEndPoint)listener.LocalEndpoint);
            var formCert = (X509Certificate2)typeof(MainForm).GetField("cert",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(form);
            string clientPin = Identity.Fingerprint(formCert);
            var server = new Connection(listener.AcceptTcpClient(), serverCert, "", true,
                remote => Identity.Matches(remote, clientPin));
            var invite = new Invite { Name = name, Fingerprint = Identity.Fingerprint(serverCert), Addresses = new[] { "127.0.0.1" } };
            typeof(MainForm).GetMethod("AttachComputer", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).Invoke(form, new object[] { outgoing, invite, edge, 0 });
            server.Start();
            return server;
        } finally { listener.Stop(); }
    }
    static bool WaitForUi(Func<bool> condition) {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!condition() && clock.ElapsedMilliseconds < 8000) {
            System.Windows.Forms.Application.DoEvents();
            Thread.Sleep(10);
        }
        return condition();
    }
    static void MultipleComputers() {
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        using (var form = new MainForm())
        using (var firstCert = Certificate())
        using (var secondCert = Certificate()) {
            var handle = form.Handle;
            var list = (System.Windows.Forms.ComboBox)typeof(MainForm).GetField("connectedComputers", flags).GetValue(form);
            using (var first = ConnectTestComputer(form, firstCert, "PC-A", 0)) {
                Check(WaitForUi(() => list.Items.Count == 1), "first computer authenticated");
                using (var second = ConnectTestComputer(form, secondCert, "PC-B", 1)) {
                    Check(WaitForUi(() => list.Items.Count == 2) && list.SelectedIndex == 0,
                        "second computer stays connected alongside the first");
                    list.SelectedIndex = 1;
                    typeof(MainForm).GetMethod("SelectComputer", flags).Invoke(form, null);
                    var selected = (Connection)typeof(MainForm).GetField("session", flags).GetValue(form);
                    Check(selected.PeerFingerprint == Identity.Fingerprint(secondCert) && list.Items.Count == 2,
                        "selecting another computer preserves both connections");
                    second.Dispose();
                    Check(WaitForUi(() => list.Items.Count == 1) && list.SelectedIndex == 0,
                        "selection falls back to the connected computer after a disconnect");
                }
            }
        }
    }
    sealed class FragmentedStream:MemoryStream {public override int Read(byte[] b,int o,int c){return base.Read(b,o,Math.Min(3,c));}}
    sealed class CountingStream:MemoryStream {public int Calls;public override void Write(byte[] b,int o,int c){Calls++;base.Write(b,o,c);}public override void WriteByte(byte b){Calls++;base.WriteByte(b);}}
    static void QueueAndReconnect(){
        using(var idleBridge=new InputBridge(packet=>{},message=>{})){
            for(int i=0;i<1000;i++){idleBridge.Receive(new Packet(1,4,-2,0),true);idleBridge.Receive(new Packet(2,1,0,0),true);idleBridge.Receive(new Packet(4,65,0,0),true);}
            Check(!idleBridge.IsControlling,"late input after return is discarded without disconnect or input injection");
        }
        var area=new System.Drawing.Rectangle(-1920,-200,3840,1280);
        Check(InputBridge.ShouldReturn(0,area,-1920,-1,0)&&InputBridge.ShouldReturn(0,area,-1920,-1,120),"outward border movement returns immediately without timed lock");
        Check(!InputBridge.ShouldReturn(0,area,-1920,1,500)&&!InputBridge.ShouldReturn(0,area,0,-1,500),"return requires outward movement at chosen border");
        Check(InputBridge.ShouldReturn(1,area,1919,1,120)&&!InputBridge.ShouldReturn(1,area,1919,-1,120),"right return and negative monitor coordinates");
        var ring=new PacketQueue(7);Packet next;bool ordered=true;
        for(int round=0;round<2000;round++){for(int i=0;i<7;i++)ordered&=ring.Add(new Packet(1,round*7+i,-i,0));for(int i=0;i<7;i++)ordered&=ring.Take(out next,0)&&next.A==round*7+i&&next.B==-i;}
        Check(ordered,"14000 movements preserve order across circular queue wraps");ring.Close();
        using(var stream=new FragmentedStream()){new Packet(1,-32767,32767,0).Write(new BinaryWriter(stream));new Packet(4,254,0,1).Write(new BinaryWriter(stream));stream.Position=0;var reader=new BinaryReader(stream);var first=Packet.Read(reader);var second=Packet.Read(reader);Check(first.A==-32767&&first.B==32767&&second.Type==4&&second.C==1,"fragmented consecutive frames retain signed values and boundaries");}
        using(var stream=new MemoryStream(new byte[12])){bool rejected=false;try{Packet.Read(new BinaryReader(stream));}catch(EndOfStreamException){rejected=true;}Check(rejected,"truncated control frame rejected");}
        int polls=0;
        int retried=0;
        using (var polling=new UpdatePolling(()=>retried++,60000,15)) {
            polling.Start();
            polling.Schedule(false,null);
            Check(WaitForUi(()=>retried==2),"startup rechecks when no release is visible");
            polling.Schedule(true,DateTime.UtcNow.AddMilliseconds(120));
            Check(!polling.CanCheck && retried==2,"GitHub limit prevents a premature check");
            Check(WaitForUi(()=>retried==3),"rate-limited check resumes after the deadline");
        }
        var limits=new System.Net.WebHeaderCollection();
        var now=DateTime.UtcNow;
        limits["Retry-After"]="90";
        Check(Updater.RetryAt(limits,now)==now.AddSeconds(90),"GitHub Retry-After honored");
        using(var polling=new UpdatePolling(()=>polls++,20)) {
            Check(polls==0,"polling waits for application startup");polling.Start();polling.Start();
            Check(polls==1,"startup checks immediately without duplicate timer");
            var deadline=DateTime.UtcNow.AddSeconds(2);
            while(polls<3&&DateTime.UtcNow<deadline){System.Windows.Forms.Application.DoEvents();Thread.Sleep(5);}
            Check(polls>=3,"updates checked repeatedly without user interaction");
            polling.Dispose();int stoppedPolls=polls;polling.Start();deadline=DateTime.UtcNow.AddMilliseconds(100);
            while(DateTime.UtcNow<deadline){System.Windows.Forms.Application.DoEvents();Thread.Sleep(5);}
            Check(polls==stoppedPolls,"disposed polling stops checks");
        }
        var defaults=new Preferences{LastInvite="saved peer",ReceiveMode=true,ShareText=false,ReceiveFiles=false};
        int startupCalls=0,saves=0;Action<bool> enable=value=>{Check(value,"migration enables startup");startupCalls++;};
        StartupEntry.ApplyAutomaticSetup(defaults,enable,()=>saves++);
        Check(defaults.AutoReconnect&&defaults.AutomaticSetupApplied&&startupCalls==1&&saves==1,"automatic setup applied once");
        Check(defaults.LastInvite=="saved peer"&&defaults.ReceiveMode&&!defaults.ShareText&&!defaults.ReceiveFiles,"setup preserves pairing role and sharing choices");
        defaults.AutoReconnect=false;StartupEntry.ApplyAutomaticSetup(defaults,enable,()=>saves++);
        Check(!defaults.AutoReconnect&&startupCalls==1&&saves==1,"later opt out preserved");
        var failed=new Preferences();try {StartupEntry.ApplyAutomaticSetup(failed,value=>{throw new IOException("blocked");},()=>saves++);}catch(IOException){}
        Check(!failed.AutomaticSetupApplied&&!failed.AutoReconnect,"startup failure leaves migration retryable");
        try {StartupEntry.ApplyAutomaticSetup(failed,value=>{},()=>{throw new IOException("disk");});}catch(IOException){}
        Check(!failed.AutomaticSetupApplied&&!failed.AutoReconnect,"save failure restores migration state");
        using(var legacy=new CountingStream())using(var current=new CountingStream()){var w=new BinaryWriter(legacy);w.Write((byte)1);w.Write(-20);w.Write(30);w.Write(0);new Packet(1,-20,30,0).Write(new BinaryWriter(current));Check(legacy.Calls==4 && current.Calls==1,"one transport write per message instead of four");Check(Convert.ToBase64String(legacy.ToArray())==Convert.ToBase64String(current.ToArray()),"wire format unchanged");}
        var queue=new PacketQueue(4);Packet p;queue.Add(new Packet(1,2,3,0));queue.Add(new Packet(1,4,-1,0));queue.Add(new Packet(4,65,1,0));queue.Add(new Packet(1,7,8,0));
        Check(queue.Take(out p,0)&&p.Type==1&&p.A==2&&p.B==3&&queue.Take(out p,0)&&p.Type==1&&p.A==4&&p.B==-1,"individual mouse displacements preserved");
        Check(queue.Take(out p,0)&&p.Type==4,"key order preserved");Check(queue.Take(out p,0)&&p.Type==1&&p.A==7,"movement does not cross key barrier");
        queue.Add(new Packet(1,32760,0,0));queue.Add(new Packet(1,20,0,0));Check(queue.Take(out p,0)&&p.A==32760&&queue.Take(out p,0)&&p.A==20,"movement range does not truncate displacement");
        queue.Add(new Packet(4,65,1,0));queue.Add(new Packet(6,0,0,0));Check(queue.Take(out p,0)&&p.Type==6&&!queue.Take(out p,0),"return drops stale input and releases control");
        queue.Add(new Packet(4,65,1,0));queue.Add(new Packet(4,66,1,0));queue.Add(new Packet(4,67,1,0));queue.Add(new Packet(4,68,1,0));Check(!queue.Add(new Packet(4,69,1,0)),"input queue stays bounded");queue.Close();Check(!queue.Add(new Packet(0,0,0,0))&&!queue.Take(out p,0),"closed queue wakes and stops");
        using(var a=Certificate())using(var b=Certificate()){
            for(int round=0;round<3;round++){using(var got=new ManualResetEvent(false)){var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();var tcp=new TcpClient();tcp.Connect(IPAddress.Loopback,((IPEndPoint)listener.LocalEndpoint).Port);var accepted=listener.AcceptTcpClient();listener.Stop();
                using(var server=new Connection(accepted,b,Identity.Fingerprint(a),true,c=>{throw new Exception("Unexpected reauthorization");}))using(var client=new Connection(tcp,a,Identity.Fingerprint(b),false)){server.Received+=message=>{if(message.Type==5)got.Set();};client.Authenticated+=()=>client.Send(new Packet(5,0,5000,1));server.Start();client.Start();Check(got.WaitOne(5000),"remembered TLS pair reconnects after disconnect "+round);}}}
            using(var ended=new ManualResetEvent(false)){var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();var tcp=new TcpClient();tcp.Connect(IPAddress.Loopback,((IPEndPoint)listener.LocalEndpoint).Port);listener.AcceptTcpClient().Close();listener.Stop();using(var client=new Connection(tcp,a,Identity.Fingerprint(b),false)){client.Closed+=()=>ended.Set();client.Start();Check(ended.WaitOne(5000)&&!client.IdentityRejected,"interrupted handshake remains retryable");}}
        }
    }
    static void NetworkBurst(){
        using(var a=Certificate())using(var b=Certificate())using(var done=new ManualResetEvent(false)){
            var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();var tcp=new TcpClient();tcp.Connect(IPAddress.Loopback,((IPEndPoint)listener.LocalEndpoint).Port);var accepted=listener.AcceptTcpClient();listener.Stop();int arrived=0;bool ordered=true;
            using(var server=new Connection(accepted,b,Identity.Fingerprint(a),true))using(var client=new Connection(tcp,a,Identity.Fingerprint(b),false)){
                server.Received+=p=>{if(p.Type==0)return;arrived++;if(p.Type!=1||p.A!=arrived||p.B!=-arrived)ordered=false;if(arrived==200)done.Set();};
                client.Authenticated+=()=>{for(int i=1;i<=200;i++)client.Send(new Packet(1,i,-i,0));};server.Start();client.Start();
                Check(done.WaitOne(5000)&&ordered,"200 batched TLS movements arrive in exact order");
            }
        }
    }
    public static void Run(){
            string previousFolder = Identity.Folder;
            string testFolder = Path.Combine(Path.GetTempPath(), "mouseDz-selftest-" + Guid.NewGuid().ToString("N"));
            Identity.Folder = testFolder;
        try {
            Check(Identity.Valid(new string('A',64)),"pairing format");Check(!Identity.Valid("abc"),"short pairing rejected");Check(!Identity.Valid(new string('Z',64)),"nonhex rejected");
            Check(Identity.Normalize("aa:bb-cc dd")=="AABBCCDD","normalization");
            Check(new Packet(1,-100,200,0).Valid(),"movement");Check(!new Packet(1,int.MinValue,0,0).Valid(),"overflow rejected");
            Check(!new Packet(4,1000,1,0).Valid(),"invalid key");Check(!new Packet(2,6,1,0).Valid(),"invalid button");Check(!new Packet(5,0,5000,2).Valid(),"protocol version");
            using(var m=new MemoryStream()){var p=new Packet(5,1,4000,1);p.Write(new BinaryWriter(m));Check(m.Length==13,"fixed packet size");m.Position=0;var q=Packet.Read(new BinaryReader(m));Check(q.Type==5&&q.A==1&&q.B==4000&&q.C==1,"round trip");}
            Check(Native.InputSize()==(IntPtr.Size==8?40:28),"Windows input ABI");
            var invite=new Invite{Name="Notebook",Addresses=new[]{"192.168.1.20","10.0.0.5"},Fingerprint=new string('A',64)};
            Invite decoded;Check(Invite.TryParse(invite.Encode(),out decoded) && decoded.Name=="Notebook" && decoded.Fingerprint==invite.Fingerprint && decoded.Addresses.Length==2,"invitation round trip");
            Check(Invite.TryParse("Convite: <"+invite.Encode()+">",out decoded) && decoded.Fingerprint==invite.Fingerprint,"invitation in message");
            Check(Invite.TryParse("\uFEFF"+invite.Encode().Insert(20,"\u200B"),out decoded),"invisible formatting ignored");
            Check(!Invite.TryParse(new string('A',8193)+invite.Encode(),out decoded),"large clipboard text rejected");
            string wrapped=invite.Encode().Insert(30,"\r\n\u00A0");Check(Invite.TryParse(wrapped,out decoded)&&decoded.Fingerprint==invite.Fingerprint,"wrapped invitation with nonbreaking spaces");
            Check(Invite.TryParse(Uri.EscapeDataString(invite.Encode()),out decoded),"URL-escaped invitation");
            var clip=new System.Windows.Forms.DataObject();clip.SetData(System.Windows.Forms.DataFormats.UnicodeText,"texto que não é convite");Check(InvitationClipboard.Read(clip)=="texto que não é convite","clipboard preserves unrecognized text");
            var html=new System.Windows.Forms.DataObject();html.SetData(System.Windows.Forms.DataFormats.Html,"<a href=\""+invite.Encode()+"\">Convite</a>");Check(Invite.TryParse(InvitationClipboard.Read(html),out decoded),"HTML clipboard invitation");
            string invitationFile=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".mouseDz");try{File.WriteAllText(invitationFile,invite.Encode());var fileClip=new System.Windows.Forms.DataObject();fileClip.SetData(System.Windows.Forms.DataFormats.FileDrop,new[]{invitationFile});Check(InvitationClipboard.Read(fileClip)==invite.Encode(),"invitation file copied from Explorer");}finally{if(File.Exists(invitationFile))File.Delete(invitationFile);}
            Check(!Invite.TryParse("mouseDz://invalid",out decoded),"malformed invitation");
            Check(!Invite.TryParse(new string('A',4097),out decoded),"oversized invitation");
            invite.Addresses=new[]{"not-an-ip"};Check(!Invite.TryParse(invite.Encode(),out decoded),"invalid address");
            invite.Addresses=new[]{"0.0.0.0"};Check(!Invite.TryParse(invite.Encode(),out decoded),"unspecified address");
            invite.Addresses=new[]{"192.168.1.20"};invite.Fingerprint="bad";Check(!Invite.TryParse(invite.Encode(),out decoded),"invalid invitation identity");
            Check(Updater.ParseVersion("v0.10.0")>Updater.ParseVersion("0.2.0"),"numeric update order");
            Check(Updater.ParseVersion("0.2.0-beta")==null && Updater.ParseVersion("1.2")==null && Updater.ParseVersion("9999999999999.2.0")==null,"malformed versions rejected");
            var asset=new ReleaseAsset{Name="mouseDz.exe",Url="https://github.com/5rs6vyg9z2-oss/mouseDz/releases/download/v0.4.0/mouseDz.exe",Size=2000,Digest="sha256:"+new string('a',64)};
            Check(Updater.ValidAsset(asset),"valid update asset");
            asset.Url="https://github.com/other/repo/releases/download/v0.4.0/mouseDz.exe";Check(!Updater.ValidAsset(asset),"other update repository rejected");
            asset.Url="http://github.com/5rs6vyg9z2-oss/mouseDz/releases/download/v0.4.0/mouseDz.exe";Check(!Updater.ValidAsset(asset),"plain HTTP rejected");
            asset.Url="https://github.com/5rs6vyg9z2-oss/mouseDz/releases/download/v0.4.0/mouseDz.exe";asset.Digest=null;Check(!Updater.ValidAsset(asset),"missing update digest rejected");
            asset.Digest="sha256:"+new string('a',64);asset.Size=16000000;Check(!Updater.ValidAsset(asset),"oversized update rejected");asset.Size=2000;
            Version latest;Check(Updater.FindRelease(new[]{new ReleaseInfo{Tag="v0.1.0",Assets=new[]{asset}}},out latest)==null,"downgrade ignored");
            Check(Updater.FindRelease(new[]{new ReleaseInfo{Tag="v0.4.0",Assets=new[]{asset}},new ReleaseInfo{Tag="v0.5.0",Draft=true,Assets=new[]{asset}}},out latest)==asset && latest.ToString()=="0.4.0","newest published valid release selected");
            var redirectBase = new Uri("https://example.com/a");
            Check(Updater.ResolveRedirect(redirectBase, "/asset").AbsoluteUri == "https://example.com/asset", "relative HTTPS redirect");
            Check(Updater.ResolveRedirect(redirectBase, "https://cdn.example.com/asset").Host == "cdn.example.com", "HTTPS redirect");
            foreach (string target in new[] { "http://example.com/x", "ftp://example.com/x", "https://user@example.com/x", "https://example.com:444/x", "", null }) {
                bool rejected = false;
                try { Updater.ResolveRedirect(redirectBase, target); }
                catch (IOException) { rejected = true; }
                Check(rejected, "unsafe redirect rejected");
            }
            Check(!Updater.InsideCache(Path.Combine(Path.GetTempPath(),"untrusted.exe")),"update paths restricted");
            Check(StartupEntry.Command(@"C:\Program Files\mouseDz\mouseDz.exe")==@"""C:\Program Files\mouseDz\mouseDz.exe"" --startup","quoted startup path");
            var targets=new Invite{Name="NOTEBOOK",Addresses=new[]{"192.168.1.20"}}.ConnectionTargets();Check(targets.Length==2 && targets[0]=="192.168.1.20" && targets[1]=="NOTEBOOK","hostname reconnect fallback");
            targets=new Invite{Name="invalid/name",Addresses=new[]{"192.168.1.20"}}.ConnectionTargets();Check(targets.Length==1,"invalid hostname excluded");
            QueueAndReconnect();NetworkBurst();
            Network(true);Network(false);Network(true,true,true);Network(true,true,false);
            using(var form=new MainForm()){
                var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
                typeof(MainForm).GetMethod("Busy",flags).Invoke(form,new object[]{true});
                var box=(System.Windows.Forms.TextBox)typeof(MainForm).GetField("invitation",flags).GetValue(form);
                var paste=(System.Windows.Forms.Button)typeof(MainForm).GetField("paste",flags).GetValue(form);
                Check(box.Enabled && paste.Enabled,"paste remains enabled in receive mode");
                var incoming=new Invite{Name="NOTEBOOK-TEST",Addresses=new[]{"192.168.1.20"},Fingerprint=new string('A',64)};
                typeof(MainForm).GetMethod("ApplyInvitation",flags).Invoke(form,new object[]{"Convite: <"+incoming.Encode()+">"});
                Check(box.Text==incoming.Encode() && box.Enabled,"pasted invitation loads controller field");
                var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();typeof(MainForm).GetField("listener",flags).SetValue(form,listener);
                typeof(MainForm).GetMethod("ApplyInvitation",flags).Invoke(form,new object[]{"convite incompleto"});
                Check(box.Text=="convite incompleto","invalid pasted text remains visible");
                Check(object.ReferenceEquals(typeof(MainForm).GetField("listener",flags).GetValue(form),listener)&&listener.Server.IsBound,"editing invitation does not disconnect receiving session");
                Check(!((System.Windows.Forms.Button)typeof(MainForm).GetField("connect",flags).GetValue(form)).Enabled,"invalid invite cannot connect");
                typeof(MainForm).GetMethod("ApplyInvitation",flags).Invoke(form,new object[]{incoming.Encode()});
                Check(((System.Windows.Forms.Button)typeof(MainForm).GetField("connect",flags).GetValue(form)).Enabled,"valid pasted invitation enables connect");
            }
            MultipleComputers();SharingTests.Run(Check);DiscoveryTests.Run(Check);
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-results.txt"),"PASS: "+checks+" checks, including invitation parsing, TLS loopback, mutual identity verification, first-access approval/denial, clipboard/file sharing and update policy.\r\n");
        } catch(Exception e) {File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-results.txt"),e.ToString());Environment.ExitCode=1;}
            finally {
                Identity.Folder = previousFolder;
                try { if (Directory.Exists(testFolder)) Directory.Delete(testFolder, true); } catch { }
            }
    }
}
}
