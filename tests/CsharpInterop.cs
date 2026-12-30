using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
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
                    File.WriteAllBytes(Path.Combine(fixture, "csharp.dpapi"),
                        ProtectedData.Protect(identity.Export(X509ContentType.Pfx, ""), null, DataProtectionScope.CurrentUser));
                }
            }
            return 0;
        }
        if (mode == "discover-listen") {
            Invite invite;
            if (!Invite.TryParse(File.ReadAllText(Path.Combine(fixture, "csharp.invite")), out invite))
                throw new IOException("Convite C# inválido.");
            using (var discovery = new PeerDiscovery(invite.Fingerprint, 0)) {
                string done = Path.Combine(fixture, "discover-done");
                File.WriteAllText(Path.Combine(fixture, "port"), discovery.BoundPort.ToString());
                for (int i = 0; i < 160 && !File.Exists(done); i++) Thread.Sleep(50);
                if (!File.Exists(done)) throw new IOException("Descoberta Java não confirmada.");
            }
            return 0;
        }

        bool files = mode == "file-listen";
        bool drag = mode == "drag-listen";
        bool sharing = mode == "share-listen" || files || drag;
        bool receiver = mode == "listen" || sharing;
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
            if (drag) { TestDrag(socket, identity, java.Fingerprint, fixture); }
            else if (files) { TestFiles(socket, identity, java.Fingerprint, fixture); }
            else if (sharing) { TestSharing(socket, identity, java.Fingerprint); }
            else
            using (var connection = new Connection(socket, identity, java.Fingerprint, receiver))
            using (var received = new ManualResetEvent(false)) {
                bool wheelReceived = false;
                connection.Received += packet => {
                    if (receiver && packet.Type == 1 && packet.A == -300 && packet.B == 825 && packet.C == 0) {
                        connection.Send(new Packet(3, -120, 1, 0));
                    }
                    if (receiver && packet.Type == 4 && packet.A == 65 && packet.B == 1 && packet.C == 0)
                        connection.Send(new Packet(4, 65, 0, 0));
                    if (receiver && packet.Type == 6) received.Set();
                    if (!receiver && packet.Type == 3 && packet.A == -120 && packet.B == 1 && packet.C == 0)
                        wheelReceived = true;
                    if (!receiver && wheelReceived && packet.Type == 4 && packet.A == 65 && packet.B == 0 && packet.C == 0)
                        received.Set();
                };
                if (!receiver) connection.Authenticated += () => {
                    connection.Send(new Packet(1, -300, 825, 0));
                    connection.Send(new Packet(4, 65, 1, 0));
                };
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

    static void TestSharing(TcpClient socket, X509Certificate2 identity, string fingerprint) {
        using (var link = new SharingLink(socket, identity, fingerprint, true))
        using (var finished = new ManualResetEvent(false)) {
            link.Ready += () => link.Send(new ShareFrame(1, new byte[] {1, 0}));
            link.Frame += frame => {
                if (frame.Kind != 2) return;
                string text = Encoding.UTF8.GetString(frame.Data);
                if (text == "Java → C#") link.Send(new ShareFrame(2, Encoding.UTF8.GetBytes("C# → Java")));
                if (text == "confirmado") finished.Set();
            };
            link.Start();
            if (!finished.WaitOne(12000)) throw new IOException("Troca de texto não confirmada.");
            Console.WriteLine("PASS texto C# ↔ Java");
        }
    }

    static void TestFiles(TcpClient socket, X509Certificate2 identity, string fingerprint, string fixture) {
        string fromJava = Path.Combine(fixture, "csharp-received.bin");
        string fromCsharp = Path.Combine(fixture, "csharp-source.bin");
        byte[] data = new byte[115217];
        new Random(183).NextBytes(data);
        File.WriteAllBytes(fromCsharp, data);
        using (var finished = new ManualResetEvent(false))
        using (var session = new SharingSession(new SharingLink(socket, identity, fingerprint, true), false, true, false)) {
            session.FileOffered += offer => session.Accept(offer.Id, fromJava);
            session.FileSaved += path => session.SendFile(fromCsharp);
            session.FileSent += id => finished.Set();
            session.Start();
            if (!finished.WaitOne(16000)) throw new IOException("O envio de ida e volta não foi confirmado.");
            Console.WriteLine("PASS arquivos C# - Java");
        }
    }

    static void TestDrag(TcpClient socket, X509Certificate2 identity, string fingerprint, string fixture) {
        string path = Path.Combine(fixture, "drag-source.bin");
        byte[] data = new byte[73421];
        new Random(290).NextBytes(data);
        File.WriteAllBytes(path, data);
        int started = 0;
        using (var done = new ManualResetEvent(false))
        using (var session = new SharingSession(new SharingLink(socket, identity, fingerprint, true), false, true)) {
            session.Changed += () => {
                if (session.CanSendDrag && Interlocked.CompareExchange(ref started, 1, 0) == 0) session.SendDragFile(path);
            };
            session.DragReady += id => session.StartDrag(new DragStart { Id = id, Edge = 0, Y = 5000 });
            session.DragFinished += result => { if (result.Copied) done.Set(); };
            session.Start();
            if (!done.WaitOne(12000)) throw new IOException("O protocolo de arraste não foi confirmado.");
            Console.WriteLine("PASS protocolo de arraste C# - Java");
        }
    }
}
