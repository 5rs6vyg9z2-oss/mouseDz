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
    static X509Certificate2 Certificate(){using(var rsa=RSA.Create(2048)){var r=new CertificateRequest("CN=mouseDz test",rsa,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);using(var c=r.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1),DateTimeOffset.UtcNow.AddDays(2)))return new X509Certificate2(c.Export(X509ContentType.Pfx,""),"",X509KeyStorageFlags.UserKeySet);}}
    static void Network(bool correctPin) {
        using(var a=Certificate())using(var b=Certificate())using(var got=new ManualResetEvent(false)) {
            var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
            var outgoing=new TcpClient();outgoing.Connect(IPAddress.Loopback,((IPEndPoint)listener.LocalEndpoint).Port);
            var incoming=listener.AcceptTcpClient();listener.Stop();
            string log="";
            using(var server=new Connection(incoming,b,Identity.Fingerprint(a),true))
            using(var client=new Connection(outgoing,a,correctPin?Identity.Fingerprint(b):new string('0',64),false)) {
                server.Received+=p=>{if(p.Type==5 && p.B==4000)got.Set();};
                server.Status+=s=>{log+=s+"\n";};client.Status+=s=>{log+=s+"\n";};
                client.Status+=s=>{if(s.StartsWith("Conectado"))client.Send(new Packet(5,0,4000,1));};
                server.Start();client.Start();
                Check(got.WaitOne(correctPin?8000:2000)==correctPin,"TLS mutual pin / reject unpaired: "+log);
            }
        }
    }
    public static void Run(){
        try {
            Check(Identity.Valid(new string('A',64)),"pairing format");Check(!Identity.Valid("abc"),"short pairing rejected");Check(!Identity.Valid(new string('Z',64)),"nonhex rejected");
            Check(Identity.Normalize("aa:bb-cc dd")=="AABBCCDD","normalization");
            Check(new Packet(1,-100,200,0).Valid(),"movement");Check(!new Packet(1,int.MinValue,0,0).Valid(),"overflow rejected");
            Check(!new Packet(4,1000,1,0).Valid(),"invalid key");Check(!new Packet(2,6,1,0).Valid(),"invalid button");Check(!new Packet(5,0,5000,2).Valid(),"protocol version");
            using(var m=new MemoryStream()){var p=new Packet(5,1,4000,1);p.Write(new BinaryWriter(m));Check(m.Length==13,"fixed packet size");m.Position=0;var q=Packet.Read(new BinaryReader(m));Check(q.Type==5&&q.A==1&&q.B==4000&&q.C==1,"round trip");}
            Check(Native.InputSize()==(IntPtr.Size==8?40:28),"Windows input ABI");
            Network(true);Network(false);
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-results.txt"),"PASS: "+checks+" checks, including TLS loopback, mutual identity verification and rejection of an unpaired peer.\r\n");
        } catch(Exception e) {File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-results.txt"),e.ToString());Environment.ExitCode=1;}
    }
}
}
