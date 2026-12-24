using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
namespace MouseDz {
sealed class SharingLink:IDisposable {
 const int FileBytesPerSecond = 8 * 1024 * 1024;
 readonly TcpClient tcp;readonly X509Certificate2 identity;readonly string expected;readonly bool server;
 readonly BlockingCollection<ShareFrame> urgent=new BlockingCollection<ShareFrame>(32),bulk=new BlockingCollection<ShareFrame>(4);
 readonly AutoResetEvent wake=new AutoResetEvent(false);SslStream stream;int closed;long sentBytes;
 readonly ConcurrentDictionary<string,bool> canceled=new ConcurrentDictionary<string,bool>();
 public event Action Ready,Closed;public event Action<ShareFrame> Frame;public event Action<string> Error;
 public bool Connected{get;private set;}
 public SharingLink(TcpClient tcp,X509Certificate2 identity,string expected,bool server){this.tcp=tcp;this.identity=identity;this.expected=expected;this.server=server;}
 public void Start(){new Thread(Run){IsBackground=true}.Start();}
 void Run(){try{
  tcp.NoDelay=true;stream=new SslStream(tcp.GetStream(),false,(s,c,chain,errors)=>Identity.Matches(c,expected));stream.ReadTimeout=10000;stream.WriteTimeout=10000;
  if(server)stream.AuthenticateAsServer(identity,true,SslProtocols.Tls12,false);else stream.AuthenticateAsClient("mouseDz",new X509CertificateCollection(new[]{identity}),SslProtocols.Tls12,false);
  if(Volatile.Read(ref closed)!=0)return;Connected=true;new Thread(Writer){IsBackground=true,Priority=ThreadPriority.BelowNormal}.Start();if(Ready!=null)Ready();
  while(Volatile.Read(ref closed)==0){var frame=ShareWire.Read(stream);if(frame.Kind!=0&&Frame!=null)Frame(frame);}
 }catch(Exception e){if(Volatile.Read(ref closed)==0&&Error!=null)Error(e.Message);}finally{Dispose();}}
 void Writer(){try{var clock=System.Diagnostics.Stopwatch.StartNew();string activeTransfer=null;while(Volatile.Read(ref closed)==0){ShareFrame frame;if(!urgent.TryTake(out frame)&&!bulk.TryTake(out frame)){sentBytes=0;clock.Restart();if(wake.WaitOne(1000))continue;frame=new ShareFrame(0,null);}if(frame.TransferId!=null&&frame.Kind==5&&canceled.ContainsKey(frame.TransferId))continue;if(frame.Kind==5&&activeTransfer!=frame.TransferId){activeTransfer=frame.TransferId;sentBytes=0;clock.Restart();}ShareWire.Write(stream,frame);if(frame.Kind==5){sentBytes+=frame.Data.Length;long expectedMs=sentBytes*1000/FileBytesPerSecond;while(expectedMs-clock.ElapsedMilliseconds>0&&Volatile.Read(ref closed)==0)Thread.Sleep((int)Math.Min(20,expectedMs-clock.ElapsedMilliseconds));}}}catch(Exception e){if(Volatile.Read(ref closed)==0&&Error!=null)Error(e.Message);Dispose();}}
 public bool Send(ShareFrame frame,bool fileChunk=false){if(Volatile.Read(ref closed)!=0)return false;bool added=(fileChunk?bulk:urgent).TryAdd(frame,fileChunk?5000:0);if(!added){Dispose();return false;}wake.Set();return true;}
 public void Cancel(string id){if(canceled.Count>64)canceled.Clear();canceled[id]=true;}
 public void Dispose(){if(Interlocked.Exchange(ref closed,1)!=0)return;Connected=false;try{tcp.Close();}catch{}try{if(stream!=null)stream.Dispose();}catch{}wake.Set();if(Closed!=null)Closed();}
}
}
