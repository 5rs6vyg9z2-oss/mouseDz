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
  public Pair(){a=Tests.Certificate();b=Tests.Certificate();var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();var tcp=new TcpClient();tcp.Connect(IPAddress.Loopback,((IPEndPoint)listener.LocalEndpoint).Port);var incoming=listener.AcceptTcpClient();listener.Stop();A=new SharingSession(new SharingLink(tcp,a,Identity.Fingerprint(b),false),true,true);B=new SharingSession(new SharingLink(incoming,b,Identity.Fingerprint(a),true),true,true);B.Start();A.Start();if(!Wait(()=>A.Negotiated&&B.Negotiated))throw new Exception("Sharing handshake timeout");}
  public void Dispose(){A.Dispose();B.Dispose();Wait(()=>!A.Busy&&!B.Busy);a.Dispose();b.Dispose();}
 }
 static FileOffer Offer(byte[] data,string name="dados.bin"){return new FileOffer{Id=Guid.NewGuid().ToString("N"),Name=name,Size=data.Length,Digest=ShareWire.Hash(data)};}
 public static void Run(Action<bool,string> assert){check=assert;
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
  }finally{foreach(string file in Directory.GetFiles(root))File.Delete(file);Directory.Delete(root);}
  check(SharingClipboard.Ignore(SharingClipboard.Received("texto remoto")),"received clipboard marker prevents echo");
  var fileClipboard=new System.Windows.Forms.DataObject();fileClipboard.SetData(System.Windows.Forms.DataFormats.FileDrop,new[]{"C:\\private.txt"});check(SharingClipboard.Ignore(fileClipboard),"file paths are not synchronized as clipboard text");
  var localClipboard=new System.Windows.Forms.DataObject();localClipboard.SetData(System.Windows.Forms.DataFormats.UnicodeText,"texto local");check(!SharingClipboard.Ignore(localClipboard),"local copied text remains eligible");
  Authentication();
 }
 static void Network(string root){
  using(var pair=new Pair()){
   string fromA=null,fromB=null;pair.B.TextReceived+=text=>fromA=text;pair.A.TextReceived+=text=>fromB=text;
   check(pair.A.SendText("Olá do A 🖱️\nsegunda linha")&&Wait(()=>fromA!=null)&&fromA=="Olá do A 🖱️\nsegunda linha","text A to B over TLS");
   check(pair.B.SendText("Texto B → A")&&Wait(()=>fromB!=null)&&fromB=="Texto B → A","text B to A over TLS");
   pair.B.SetOptions(false,true);check(Wait(()=>!pair.A.CanSendText)&&!pair.A.SendText("não enviar"),"clipboard opt-out respected on both directions");pair.B.SetOptions(true,true);check(Wait(()=>pair.A.CanSendText),"clipboard sharing resumes after opt-in");
   check(!pair.A.SendText(new string('x',ShareWire.MaxText+1)),"large clipboard payload rejected");check(!pair.A.SendText(new string((char)0xd800,1)),"malformed clipboard Unicode does not crash sender");
   string input=Path.Combine(root,"origem.bin"),destination=Path.Combine(root,"recebido.bin");byte[] content=new byte[4*1024*1024];new Random(13).NextBytes(content);File.WriteAllBytes(input,content);
   string received=null;Action<FileOffer> accept=offer=>pair.B.Accept(offer.Id,destination);pair.B.FileOffered+=accept;pair.B.FileSaved+=path=>received=path;
   bool textDuring=false;pair.A.Status+=message=>{if(message.StartsWith("Enviando ")&&!textDuring){textDuring=true;pair.A.SendText("texto durante arquivo");}};
   check(pair.A.SendFile(input)&&Wait(()=>received!=null,15000),"file transfer completed over mutual TLS");check(ShareWire.Hash(File.ReadAllBytes(received))==ShareWire.Hash(content),"transferred file bytes match");check(Wait(()=>!pair.A.Busy)&&fromA=="texto durante arquivo","text delivered while bulk transfer is active");pair.B.FileOffered-=accept;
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
}
}
