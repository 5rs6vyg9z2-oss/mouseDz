using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
namespace MouseDz {
static class SharingTests {
 static Action<bool,string> check;
 static bool Wait(Func<bool> condition,int milliseconds=8000){var clock=System.Diagnostics.Stopwatch.StartNew();while(clock.ElapsedMilliseconds<milliseconds){if(condition())return true;Thread.Sleep(10);}return condition();}
 static bool Fails(Action action){try{action();return false;}catch(IOException){return true;}catch(System.Runtime.Serialization.SerializationException){return true;}}
 sealed class Pair:IDisposable {
  public readonly SharingSession A,B;readonly X509Certificate2 a,b;
  public Pair(bool dragB=true){a=Tests.Certificate();b=Tests.Certificate();var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();var tcp=new TcpClient();tcp.Connect(IPAddress.Loopback,((IPEndPoint)listener.LocalEndpoint).Port);var incoming=listener.AcceptTcpClient();listener.Stop();A=new SharingSession(new SharingLink(tcp,a,Identity.Fingerprint(b),false),true,true);B=new SharingSession(new SharingLink(incoming,b,Identity.Fingerprint(a),true),true,true,dragB);B.Start();A.Start();if(!Wait(()=>A.Negotiated&&B.Negotiated&&B.PeerSupportsDrag&&(!dragB||A.PeerSupportsDrag)))throw new Exception("Sharing handshake timeout");}
  public void Dispose(){A.Dispose();B.Dispose();Wait(()=>!A.Busy&&!B.Busy);a.Dispose();b.Dispose();}
 }
 static FileOffer Offer(byte[] data,string name="dados.bin"){return new FileOffer{Id=Guid.NewGuid().ToString("N"),Name=name,Size=data.Length,Digest=ShareWire.Hash(data)};}
 public static void Run(Action<bool,string> assert){check=assert;
  int attempts=0;bool delivered=false;
  check(ClipboardAccess.Try(()=>{attempts++;if(attempts<4)throw new System.Runtime.InteropServices.ExternalException("busy");delivered=true;},()=>true,ms=>{})&&delivered&&attempts==4,"busy clipboard retries until delivery");
  attempts=0;check(!ClipboardAccess.Try(()=>{attempts++;throw new System.Runtime.InteropServices.ExternalException("busy");},()=>true,ms=>{})&&attempts==6,"clipboard retries bounded per worker");
  attempts=0;check(!ClipboardAccess.Try(()=>attempts++,()=>false,ms=>{})&&attempts==0,"clipboard cancellation prevents writes after disconnect or opt out");
  attempts=0;check(!ClipboardAccess.Try(()=>{attempts++;throw new System.Runtime.InteropServices.ExternalException("busy");},()=>attempts==0,ms=>{})&&attempts==1,"clipboard cancellation interrupts retries");
  check(ShareWire.SafeName("relatório.txt"),"unicode file name accepted");foreach(string name in new[]{"../x","..\\x","CON","AUX.txt","x:stream","file.","file ","x"+(char)0+"y",""})check(!ShareWire.SafeName(name),"unsafe file name rejected: "+name);
  check(!new FileOffer{Id=Guid.NewGuid().ToString("N"),Name="a",Size=ShareWire.MaxFile+1,Digest=new string('a',64)}.Valid(),"oversize file rejected");
  using(var memory=new MemoryStream()){ShareWire.Write(memory,new ShareFrame(2,System.Text.Encoding.UTF8.GetBytes("Olá 🖱️\r\nlinha 2")));memory.Position=0;var frame=ShareWire.Read(memory);check(frame.Kind==2&&System.Text.Encoding.UTF8.GetString(frame.Data)=="Olá 🖱️\r\nlinha 2","sharing Unicode frame round trip");}
  check(Fails(()=>ShareWire.Read(new MemoryStream(new byte[]{2,255,255,255,127}))),"huge frame rejected before payload allocation");check(Fails(()=>ShareWire.Read(new MemoryStream(new byte[]{5,16,0,0,0,new byte(),0,0,0,0,0,0,0,0,0,0,0,0,0,0,0}))),"short chunk rejected");
  string root=Path.Combine(Path.GetTempPath(),"mouseDz-sharing-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
  try{
   byte[] bytes=System.Text.Encoding.UTF8.GetBytes("conteúdo de teste");string target=Path.Combine(root,"arquivo.txt");File.WriteAllText(target,"preservar");string saved;
   using(var receive=new FileReceive(Offer(bytes),target)){receive.Write(0,bytes,0,bytes.Length);saved=receive.Finish();}check(saved!=target&&File.ReadAllText(target)=="preservar"&&File.ReadAllText(saved)=="conteúdo de teste","existing destination preserved and unique name committed");
   using(var receive=new FileReceive(Offer(new byte[0]),Path.Combine(root,"vazio.txt"))){saved=receive.Finish();}check(new FileInfo(saved).Length==0,"empty file verified");
   using(var receive=new FileReceive(Offer(bytes),Path.Combine(root,"incompleto.txt"))){receive.Write(0,bytes,0,1);check(Fails(()=>receive.Finish()),"truncated file not committed");}
   var wrong=Offer(bytes);wrong.Digest=new string('0',64);using(var receive=new FileReceive(wrong,Path.Combine(root,"corrompido.txt"))){receive.Write(0,bytes,0,bytes.Length);check(Fails(()=>receive.Finish()),"hash mismatch not committed");}
   using(var receive=new FileReceive(Offer(bytes),Path.Combine(root,"ordem.txt"))){check(Fails(()=>receive.Write(1,bytes,0,1)),"wrong file offset rejected");check(Fails(()=>receive.Write(0,new byte[ShareWire.Chunk+1],0,ShareWire.Chunk+1)),"oversize chunk rejected");}
   check(Directory.GetFiles(root,"*.mousedz.part").Length==0,"aborted partial files removed");
   Network(root);
   DragNetwork(root);
   ControlDuringFile(root);
  }finally{foreach(string file in Directory.GetFiles(root))File.Delete(file);Directory.Delete(root);}
  check(SharingClipboard.Ignore(SharingClipboard.Received("texto remoto")),"received clipboard marker prevents echo");
  var fileClipboard=new System.Windows.Forms.DataObject();fileClipboard.SetData(System.Windows.Forms.DataFormats.FileDrop,new[]{"C:\\private.txt"});check(SharingClipboard.Ignore(fileClipboard),"file paths are not synchronized as clipboard text");
  var localClipboard=new System.Windows.Forms.DataObject();localClipboard.SetData(System.Windows.Forms.DataFormats.UnicodeText,"texto local");check(!SharingClipboard.Ignore(localClipboard),"local copied text remains eligible");
  Authentication();
 }
 static void DragNetwork(string root){
  check(DragCoordinator.NativeAction(false,false,true)==System.Windows.Forms.DragAction.Continue,"native drag stays active on logical button without synthetic destination click");
  check(DragCoordinator.NativeAction(false,false,false)==System.Windows.Forms.DragAction.Drop,"native drag drops only on authenticated or physical release");
  check(DragCoordinator.NativeAction(true,false,true)==System.Windows.Forms.DragAction.Cancel&&DragCoordinator.NativeAction(false,true,true)==System.Windows.Forms.DragAction.Cancel,"disconnect and Escape cancel instead of dropping");
  var release=new DragReleaseLatch();release.Begin();check(release.HoldRelease()&&release.Running()&&!release.Running(),"early physical button release delivered exactly once after remote readiness");release.Begin();release.HoldRelease();release.Reset();check(!release.Running(),"canceled handoff clears deferred release");release.Begin();check(!release.Running()&&!release.HoldRelease(),"normal release passes through after remote readiness");
  var start=new DragStart{Id=Guid.NewGuid().ToString("N"),Edge=1,Y=9300,LocalInput=true};
  using(var nativeSource=new System.Windows.Forms.Form()){
   IntPtr handle=nativeSource.Handle;int queries=0;nativeSource.QueryContinueDrag+=(s,e)=>{queries++;e.Action=System.Windows.Forms.DragAction.Cancel;};
   var nativeData=new System.Windows.Forms.DataObject();nativeData.SetData(System.Windows.Forms.DataFormats.FileDrop,new[]{Path.Combine(root,"origem.bin")});
   check(nativeSource.DoDragDrop(nativeData,System.Windows.Forms.DragDropEffects.Copy)==System.Windows.Forms.DragDropEffects.None&&queries>0,"real Windows OLE loop starts from hidden host and cancels without mouse injection");
  }
  using(var stream=new MemoryStream()){ShareWire.Write(stream,new ShareFrame(9,ShareWire.Json(start)));stream.Position=0;var frame=ShareWire.Read(stream);var read=ShareWire.Parse<DragStart>(frame.Data);check(frame.Kind==9&&read.Valid()&&read.LocalInput&&read.Edge==1&&read.Y==9300,"native drag metadata survives framing");}
  check(!new DragStart{Id="../file",Edge=0,Y=0}.Valid()&&!new DragStart{Id=start.Id,Edge=2,Y=0}.Valid()&&!new DragStart{Id=start.Id,Edge=0,Y=10001}.Valid(),"invalid drag identity edge and coordinates rejected");
  var data=new System.Windows.Forms.DataObject();data.SetData(System.Windows.Forms.DataFormats.FileDrop,new[]{Path.Combine(root,"relatório.txt")});check(DragCoordinator.Selection(data)==Path.Combine(root,"relatório.txt"),"single local file drag selected without clipboard changes");
  data.SetData(System.Windows.Forms.DataFormats.FileDrop,new[]{"C:\\a.txt","C:\\b.txt"});check(DragCoordinator.Selection(data)==null,"multiple drag files rejected explicitly");
  data.SetData(System.Windows.Forms.DataFormats.FileDrop,new[]{@"\\server\share\file.txt"});check(DragCoordinator.Selection(data)==null,"network drag paths rejected before opening");
  string previousFolder=Identity.Folder;string stageFolder=Path.Combine(root,"drag-private");
  try{Identity.Folder=stageFolder;var offer=Offer(new byte[]{1,2,3},"arrastado.txt");offer.Drag=true;string path=DragStorage.Reserve(offer);check(Path.GetDirectoryName(Path.GetDirectoryName(path))==DragStorage.Root&&Path.GetFileName(path)==offer.Name,"staging uses private generated directory and safe leaf name");File.WriteAllText(path,"stage");string outside=Path.Combine(root,"preservar-fora.txt");File.WriteAllText(outside,"preservar");DragStorage.Discard(outside);check(File.Exists(outside),"staging cleanup cannot delete outside cache");DragStorage.Discard(path);check(!File.Exists(path)&&!Directory.Exists(Path.GetDirectoryName(path)),"canceled staged drag removed");}
  finally{Identity.Folder=previousFolder;if(Directory.Exists(stageFolder))Directory.Delete(stageFolder,true);}
  using(var oldPeer=new Pair(false)){
   check(!oldPeer.A.PeerSupportsDrag&&!oldPeer.A.CanSendDrag&&oldPeer.A.SendDragFile(Path.Combine(root,"origem.bin"))==null,"legacy peer keeps native extension disabled before any file offer");
   string text=null;oldPeer.B.TextReceived+=value=>text=value;check(oldPeer.A.SendText("compatível")&&Wait(()=>text=="compatível"),"legacy peer text remains usable");
   Thread.Sleep(1100);oldPeer.B.RefreshOptions();oldPeer.B.RefreshOptions();oldPeer.B.RefreshOptions();Thread.Sleep(100);check(!oldPeer.A.PeerSupportsDrag,"later repeated option announcements cannot enable legacy drag");
  }
  using(var pair=new Pair()){
   string input=Path.Combine(root,"arrastar.txt"),destination=Path.Combine(root,"arrastar-recebido.txt");byte[] bytes=new byte[256*1024];new Random(35).NextBytes(bytes);File.WriteAllBytes(input,bytes);
   string saved=null,ready=null;bool advertised=false,readyAfterVerified=false;DragStart requested=null;DragResult result=null;string accepted=null,running=null;
   pair.B.FileOffered+=offer=>{advertised=offer.Drag;pair.B.Accept(offer.Id,destination);};
   pair.B.FileReceived+=(offer,path)=>{saved=path;pair.B.MarkDragReady(offer.Id);};pair.A.DragReady+=id=>{readyAfterVerified=saved!=null;ready=id;};
   pair.B.DragRequested+=value=>requested=value;pair.A.DragAccepted+=id=>accepted=id;pair.A.DragRunning+=id=>running=id;pair.A.DragFinished+=value=>result=value;
   string transfer=pair.A.SendDragFile(input);check(transfer!=null&&Wait(()=>ready==transfer)&&advertised&&readyAfterVerified,"drag ready requires verified staged file and second acknowledgement");
   check(ShareWire.Hash(File.ReadAllBytes(saved))==ShareWire.Hash(bytes)&&File.Exists(input),"drag staging preserves original and exact file content");
   start=new DragStart{Id=transfer,Edge=0,Y=5000,LocalInput=false};check(pair.A.StartDrag(start)&&Wait(()=>requested!=null)&&requested.Id==transfer,"drag handoff reaches authenticated peer");
   check(pair.B.AcceptDrag(transfer)&&Wait(()=>accepted==transfer),"destination acknowledges before mouse handoff");
   check(pair.B.RunDrag(transfer)&&Wait(()=>running==transfer),"native loop readiness releases deferred button up");
   check(pair.B.FinishDrag(transfer,true)&&Wait(()=>result!=null)&&result.Copied,"native copy result returns to sender");
   string reversed=null,reverseReady=null,reverseDestination=Path.Combine(root,"arrastar-de-volta.txt");pair.A.FileOffered+=offer=>pair.A.Accept(offer.Id,reverseDestination);pair.A.FileReceived+=(offer,path)=>{reversed=path;pair.A.MarkDragReady(offer.Id);};pair.B.DragReady+=id=>reverseReady=id;
   check(Wait(()=>!pair.A.Busy),"first drag file channel released");string reverse=pair.B.SendDragFile(input);check(reverse!=null&&Wait(()=>reverseReady==reverse)&&ShareWire.Hash(File.ReadAllBytes(reversed))==ShareWire.Hash(bytes),"reverse drag staging and ready confirmation");
   DragStart reverseStart=null;pair.A.DragRequested+=value=>reverseStart=value;check(pair.B.StartDrag(new DragStart{Id=reverse,Edge=1,Y=7000,LocalInput=true})&&Wait(()=>reverseStart!=null)&&reverseStart.LocalInput,"reverse handoff restores original physical mouse owner");
   string canceled=null;pair.A.TransferCanceled+=id=>canceled=id;pair.B.CancelDrag(reverse);check(Wait(()=>canceled==reverse),"drag cancellation reaches peer independently of input channel");
   check(Wait(()=>!pair.A.Busy&&!pair.B.Busy),"drag transfer workers released before next operation");string early=pair.A.SendDragFile(input);pair.A.CancelDrag(early);check(Wait(()=>!pair.A.Busy)&&File.Exists(input)&&ShareWire.Hash(File.ReadAllBytes(input))==ShareWire.Hash(bytes),"early drag cancellation releases source file without changing it");
  }
 }
 static void Network(string root){
  using(var pair=new Pair()){
   string fromA=null,fromB=null;pair.B.TextReceived+=text=>fromA=text;pair.A.TextReceived+=text=>fromB=text;
   check(pair.A.SendText("Olá do A 🖱️\nsegunda linha")&&Wait(()=>fromA!=null)&&fromA=="Olá do A 🖱️\nsegunda linha","text A to B over TLS");
   check(pair.B.SendText("Texto B → A")&&Wait(()=>fromB!=null)&&fromB=="Texto B → A","text B to A over TLS");
   pair.B.SetOptions(false,true);check(Wait(()=>!pair.A.CanSendText)&&!pair.A.SendText("não enviar"),"clipboard opt-out respected on both directions");pair.B.SetOptions(true,true);check(Wait(()=>pair.A.CanSendText),"clipboard sharing resumes after opt-in");
   check(pair.A.PeerTextEnabled&&pair.A.PeerReceiveFilesEnabled,"peer sharing permissions reported after negotiation");
   check(MainForm.SharingSummary(pair.A,true,true).Contains("ativo nos dois PCs"),"sharing summary confirms both text permissions");
   pair.B.SetOptions(false,false);check(Wait(()=>!pair.A.PeerTextEnabled&&!pair.A.PeerReceiveFilesEnabled)&&MainForm.SharingSummary(pair.A,true,true).Contains("desativado no outro PC"),"remote opt out identified instead of generic connected status");
   pair.B.SetOptions(true,true);pair.B.RefreshOptions();check(Wait(()=>pair.A.CanSendText&&pair.A.CanSendFile),"capabilities refresh restores file and text availability");
   int repeated=0;pair.B.TextReceived+=text=>{if(text=="texto repetido")Interlocked.Increment(ref repeated);};
   pair.A.SendText("texto repetido");check(Wait(()=>repeated==1),"first identical text delivered");pair.B.SendText("resposta intermediária");check(Wait(()=>fromB=="resposta intermediária"),"intermediate reverse text delivered");pair.A.SendText("texto repetido");check(Wait(()=>repeated==2),"same text can be copied again after reverse clipboard change");
   check(!pair.A.SendText(new string('x',ShareWire.MaxText+1)),"large clipboard payload rejected");check(!pair.A.SendText(new string((char)0xd800,1)),"malformed clipboard Unicode does not crash sender");
   string input=Path.Combine(root,"origem.bin"),destination=Path.Combine(root,"recebido.bin");byte[] content=new byte[4*1024*1024];new Random(13).NextBytes(content);File.WriteAllBytes(input,content);
   string received=null;Action<FileOffer> accept=offer=>pair.B.Accept(offer.Id,destination);pair.B.FileOffered+=accept;pair.B.FileSaved+=path=>received=path;
   bool textDuring=false;pair.A.Status+=message=>{if(message.StartsWith("Enviando ")&&!textDuring){textDuring=true;pair.A.SendText("texto durante arquivo");}};
   check(pair.A.SendFile(input)&&Wait(()=>received!=null,15000),"file transfer completed over mutual TLS");check(ShareWire.Hash(File.ReadAllBytes(received))==ShareWire.Hash(content),"transferred file bytes match");check(Wait(()=>!pair.A.Busy)&&fromA=="texto durante arquivo","text delivered while bulk transfer is active");pair.B.FileOffered-=accept;
   string reverse=null,reversePath=Path.Combine(root,"volta-🖱.bin");pair.A.FileOffered+=offer=>pair.A.Accept(offer.Id,reversePath);pair.A.FileSaved+=path=>reverse=path;
   check(pair.B.SendFile(input)&&Wait(()=>reverse!=null,15000)&&Wait(()=>!pair.B.Busy),"reverse file transfer acknowledged");check(ShareWire.Hash(File.ReadAllBytes(reverse))==ShareWire.Hash(content),"reverse file bytes match with Unicode destination");
   Action<FileOffer> reject=offer=>pair.B.Reject(offer.Id);pair.B.FileOffered+=reject;check(pair.A.SendFile(input)&&Wait(()=>!pair.A.Busy),"file rejection releases sender");pair.B.FileOffered-=reject;
   string interrupted=Path.Combine(root,"cancelado.bin");Action<FileOffer> cancel=offer=>{pair.B.Accept(offer.Id,interrupted);pair.A.Cancel();};pair.B.FileOffered+=cancel;check(pair.A.SendFile(input)&&Wait(()=>!pair.A.Busy)&&Wait(()=>!pair.B.Busy),"file cancellation releases both sides");check(!File.Exists(interrupted)&&Directory.GetFiles(root,"*.mousedz.part").Length==0,"canceled transfer leaves no committed or partial file");pair.B.FileOffered-=cancel;
   pair.B.SetOptions(true,false);check(Wait(()=>!pair.A.CanSendFile)&&!pair.A.SendFile(input),"receiver can disable file requests");
  }
  using(var pair=new Pair()){
   string path=Path.Combine(root,"queda.bin"),source=Path.Combine(root,"origem.bin");pair.B.FileOffered+=offer=>{pair.B.Accept(offer.Id,path);pair.A.Dispose();};check(pair.A.SendFile(source)&&Wait(()=>pair.B.IsClosed)&&!File.Exists(path),"disconnect aborts receive");check(Directory.GetFiles(root,"*.mousedz.part").Length==0,"disconnect removes partial file");
  }
 }
 static void Authentication(){using(var a=Tests.Certificate())using(var b=Tests.Certificate())using(var done=new ManualResetEvent(false)){
  var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();var tcp=new TcpClient();tcp.Connect(IPAddress.Loopback,((IPEndPoint)listener.LocalEndpoint).Port);var incoming=listener.AcceptTcpClient();listener.Stop();bool accepted=false;
  using(var server=new SharingLink(incoming,b,new string('0',64),true))using(var client=new SharingLink(tcp,a,Identity.Fingerprint(b),false)){server.Ready+=()=>accepted=true;server.Closed+=()=>done.Set();server.Start();client.Start();check(done.WaitOne(5000)&&!accepted,"unpaired sharing identity rejected");}
 }}
 static void ControlDuringFile(string root){
  using(var pair=new Pair())using(var a=Tests.Certificate())using(var b=Tests.Certificate())using(var auth=new ManualResetEvent(false))using(var bulk=new ManualResetEvent(false))using(var echoed=new ManualResetEvent(false)){
   var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();var tcp=new TcpClient();tcp.Connect(IPAddress.Loopback,((IPEndPoint)listener.LocalEndpoint).Port);var accepted=listener.AcceptTcpClient();listener.Stop();
   using(var receiver=new Connection(accepted,b,Identity.Fingerprint(a),true))using(var controller=new Connection(tcp,a,Identity.Fingerprint(b),false)){
    const int total=200;long[] sent=new long[total];double[] delay=new double[total];int arrived=0,during=0;bool ordered=true;
    receiver.Received+=p=>{if(p.Type==1)receiver.Send(p);};controller.Authenticated+=()=>auth.Set();
    controller.Received+=p=>{if(p.Type!=1)return;int index=p.A-1;if(index<0||index>=total){ordered=false;return;}if(index!=arrived)ordered=false;delay[index]=(System.Diagnostics.Stopwatch.GetTimestamp()-sent[index])*1000.0/System.Diagnostics.Stopwatch.Frequency;arrived++;if(pair.A.Busy)during++;if(arrived==total)echoed.Set();};
    receiver.Start();controller.Start();check(auth.WaitOne(5000),"dedicated input channel authenticated for bulk concurrency test");
    string source=Path.Combine(root,"origem.bin"),destination=Path.Combine(root,"com-mouse.bin");string received=null;
    pair.B.FileOffered+=offer=>pair.B.Accept(offer.Id,destination);pair.B.FileSaved+=path=>received=path;pair.A.Status+=message=>{if(message.StartsWith("Enviando "))bulk.Set();};
    check(pair.A.SendFile(source)&&bulk.WaitOne(5000),"bulk transfer running before input measurements");
    for(int i=0;i<total;i++){sent[i]=System.Diagnostics.Stopwatch.GetTimestamp();controller.Send(new Packet(1,i+1,-i-1,0));Thread.Sleep(2);}
    check(echoed.WaitOne(5000)&&ordered&&arrived==total&&during>0,"all 200 control movements echoed in order while file copy is active");
    check(Wait(()=>received!=null,15000)&&ShareWire.Hash(File.ReadAllBytes(received))==ShareWire.Hash(File.ReadAllBytes(source)),"file remains intact during concurrent mouse traffic");
    Array.Sort(delay);double sum=0;foreach(double value in delay)sum+=value;
    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"performance-results.txt"),"Local TLS loopback with 4 MiB file copy; 200 input echoes; during transfer="+during+"; mean="+(sum/total).ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+" ms; p95="+delay[189].ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+" ms; max="+delay[199].ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+" ms. This is transport RTT, not physical display latency.\r\n");
   }
  }
 }
}
}
