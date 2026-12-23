using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
namespace MouseDz {
// Discovery supplies routing hints only. TLS still verifies the saved peer identity.
sealed class PeerDiscovery:IDisposable {
 public const int Port=48767;readonly UdpClient socket;readonly string identity;int stopped;long lastReply;
 public int BoundPort{get{return ((IPEndPoint)socket.Client.LocalEndPoint).Port;}}
 public PeerDiscovery(string fingerprint,int port=Port){identity=fingerprint;socket=new UdpClient(new IPEndPoint(IPAddress.Any,port));new Thread(Listen){IsBackground=true}.Start();}
 public static string Reply(string request,string identity){if(request==null||request.Length>256)return null;var parts=request.Split('|');Guid nonce;if(parts.Length!=3||parts[0]!="mouseDz.find1"||!Guid.TryParseExact(parts[1],"N",out nonce)||parts[2]!=identity||!Identity.Valid(identity))return null;return "mouseDz.here1|"+parts[1]+"|"+identity;}
 public static bool ValidReply(string value,string nonce,string identity){return value=="mouseDz.here1|"+nonce+"|"+identity;}
 void Listen(){while(Volatile.Read(ref stopped)==0){try{var endpoint=new IPEndPoint(IPAddress.Any,0);byte[] data=socket.Receive(ref endpoint);if(data.Length>256)continue;string reply=Reply(Encoding.ASCII.GetString(data),identity);if(reply==null)continue;long now=Stopwatch.GetTimestamp();if(lastReply!=0&&(now-lastReply)*1000/Stopwatch.Frequency<100)continue;lastReply=now;byte[] response=Encoding.ASCII.GetBytes(reply);socket.Send(response,response.Length,endpoint);}catch(SocketException){if(stopped!=0)return;}catch(ObjectDisposedException){return;}}}
 public static IPAddress Find(string identity,Func<bool> canceled,IPEndPoint[] targets=null,int waitMs=1200){
  if(!Identity.Valid(identity))return null;
  try{using(var client=new UdpClient(AddressFamily.InterNetwork)){
   client.EnableBroadcast=true;client.Client.ReceiveTimeout=120;string nonce=Guid.NewGuid().ToString("N");byte[] query=Encoding.ASCII.GetBytes("mouseDz.find1|"+nonce+"|"+identity);
   foreach(var target in targets??Broadcasts()){if(canceled())return null;try{client.Send(query,query.Length,target);}catch(SocketException){}}
   var clock=Stopwatch.StartNew();while(clock.ElapsedMilliseconds<waitMs&&!canceled()){try{var sender=new IPEndPoint(IPAddress.Any,0);byte[] response=client.Receive(ref sender);if(response.Length<=256&&sender.Address.AddressFamily==AddressFamily.InterNetwork&&!sender.Address.Equals(IPAddress.Any)&&!sender.Address.Equals(IPAddress.Broadcast)&&ValidReply(Encoding.ASCII.GetString(response),nonce,identity))return sender.Address;}catch(SocketException e){if(e.SocketErrorCode!=SocketError.TimedOut&&e.SocketErrorCode!=SocketError.WouldBlock)break;}}
  }}catch(SocketException){}catch(NetworkInformationException){}
  return null;
 }
 static IPEndPoint[] Broadcasts(){var result=new List<IPEndPoint>();result.Add(new IPEndPoint(IPAddress.Broadcast,Port));var known=new HashSet<string>();known.Add(IPAddress.Broadcast.ToString());
  foreach(var adapter in NetworkInterface.GetAllNetworkInterfaces()){if(adapter.OperationalStatus!=OperationalStatus.Up||adapter.NetworkInterfaceType==NetworkInterfaceType.Loopback||adapter.NetworkInterfaceType==NetworkInterfaceType.Tunnel)continue;foreach(var entry in adapter.GetIPProperties().UnicastAddresses){if(entry.Address.AddressFamily!=AddressFamily.InterNetwork||entry.IPv4Mask==null)continue;byte[] ip=entry.Address.GetAddressBytes(),mask=entry.IPv4Mask.GetAddressBytes(),broadcast=new byte[4];for(int i=0;i<4;i++)broadcast[i]=(byte)(ip[i]|(byte)~mask[i]);var address=new IPAddress(broadcast);if(known.Add(address.ToString()))result.Add(new IPEndPoint(address,Port));}}
  return result.ToArray();
 }
 public void Dispose(){if(Interlocked.Exchange(ref stopped,1)!=0)return;socket.Close();}
}
}
