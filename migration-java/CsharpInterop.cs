using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using MouseDz;

static class CsharpInterop {
    static int Main(string[] args) {
        string mode = args[0], fixture = args[1];
        const string password = "changeit";
        string identityPath = Path.Combine(fixture, "csharp.pfx");
        if (mode == "init") {
            using (var key = RSA.Create(2048)) {
                var request = new CertificateRequest("CN=mouseDz C# Interop", key, HashAlgorithmName.SHA256,
                    RSASignaturePadding.Pkcs1);
                using (var identity = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(2))) {
                    File.WriteAllBytes(identityPath, identity.Export(X509ContentType.Pfx, password));
                    var invite = new Invite { Name = "PC C# de teste", Addresses = new[] { "127.0.0.1" },
                        Fingerprint = Identity.Fingerprint(identity) };
                    File.WriteAllText(Path.Combine(fixture, "csharp.invite"), invite.Encode());
                }
            }
            return 0;
        }

        bool receiver = mode == "listen";
        var listener = new TcpListener(IPAddress.Loopback, 0);
        TcpClient socket = null;
        try {
            if (receiver) {
                listener.Start();
                File.WriteAllText(Path.Combine(fixture, "port"), ((IPEndPoint)listener.LocalEndpoint).Port.ToString());
                socket = listener.AcceptTcpClient();
            } else {
                socket = new TcpClient();
                socket.Connect(IPAddress.Loopback, int.Parse(File.ReadAllText(Path.Combine(fixture, "port"))));
            }
            Invite java;
            if (!Invite.TryParse(File.ReadAllText(Path.Combine(fixture, "java.invite")), out java))
                throw new IOException("Convite Java inválido.");
            using (var identity = new X509Certificate2(identityPath, password))
            using (var connection = new Connection(socket, identity, java.Fingerprint, receiver))
            using (var received = new ManualResetEvent(false)) {
                connection.Received += packet => {
                    if (receiver && packet.Type == 1 && packet.A == -300 && packet.B == 825 && packet.C == 0) {
                        connection.Send(new Packet(3, -120, 1, 0));
                    }
                    if (receiver && packet.Type == 6) received.Set();
                    if (!receiver && packet.Type == 3 && packet.A == -120 && packet.B == 1 && packet.C == 0)
                        received.Set();
                };
                if (!receiver) connection.Authenticated += () => connection.Send(new Packet(1, -300, 825, 0));
                connection.Start();
                if (!received.WaitOne(10000)) throw new IOException(connection.LastError ?? "Pacote ausente.");
            }
            Console.WriteLine("PASS C# " + (receiver ? "recebe" : "controla"));
            return 0;
        } finally {
            if (socket != null) socket.Dispose();
            listener.Stop();
        }
    }
}
