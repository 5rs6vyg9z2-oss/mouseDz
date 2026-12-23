using System;
using System.Net;
namespace MouseDz {
static class DiscoveryTests {
 public static void Run(Action<bool,string> check){
  string identity=new string('A',64),nonce=Guid.NewGuid().ToString("N");
  string reply=PeerDiscovery.Reply("mouseDz.find1|"+nonce+"|"+identity,identity);
  check(PeerDiscovery.ValidReply(reply,nonce,identity),"discovery matches saved identity and request");
  check(!PeerDiscovery.ValidReply(reply,Guid.NewGuid().ToString("N"),identity),"stale discovery reply rejected");
  check(!PeerDiscovery.ValidReply(reply,nonce,new string('B',64)),"different discovery identity rejected");
  check(PeerDiscovery.Reply("mouseDz.find1|bad|"+identity,identity)==null,"invalid discovery nonce rejected");
  check(PeerDiscovery.Reply(new string('x',257),identity)==null,"oversize discovery request ignored");
  check(PeerDiscovery.Reply("mouseDz.find1|"+nonce+"|"+new string('B',64),identity)==null,"receiver only answers its own identity");
  using(var responder=new PeerDiscovery(identity,0)){
   var targets=new[]{new IPEndPoint(IPAddress.Loopback,responder.BoundPort)};
   check(IPAddress.Loopback.Equals(PeerDiscovery.Find(identity,()=>false,targets,1000)),"known peer found through actual UDP exchange");
   check(PeerDiscovery.Find(new string('B',64),()=>false,targets,200)==null,"unknown UDP peer not selected");
   check(PeerDiscovery.Find(identity,()=>true,targets,1000)==null,"discovery cancellation stops immediately");
  }
  var original=new Invite{Name="NOTEBOOK",Fingerprint=identity,Addresses=new[]{"192.168.1.2","192.168.1.3"}};
  var learned=original.RememberVerified("192.168.1.9");
  check(learned.Addresses[0]=="192.168.1.9"&&learned.Name==original.Name&&learned.Fingerprint==identity,"verified address remembered without replacing identity");
  check(learned.RememberVerified("192.168.1.9").Addresses.Length==3,"remembered addresses deduplicated");
  for(int i=10;i<30;i++)learned=learned.RememberVerified("192.168.1."+i);
  check(learned.Addresses.Length==8&&learned.Addresses[0]=="192.168.1.29","address history bounded with most recent first");
  Invite loaded;check(Invite.TryParse(learned.Encode(),out loaded)&&loaded.Addresses[0]=="192.168.1.29"&&loaded.Fingerprint==identity,"learned route survives saved invitation round trip");
  check(original.RememberVerified("not-an-IP").Encode()==original.Encode(),"invalid route does not alter saved peer");
 }
}
}
