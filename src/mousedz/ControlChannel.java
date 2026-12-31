package mousedz;

import java.io.BufferedInputStream;
import java.io.BufferedOutputStream;
import java.io.DataInputStream;
import java.io.DataOutputStream;
import java.io.IOException;
import java.net.Socket;
import java.security.GeneralSecurityException;
import java.security.KeyStore;
import java.security.MessageDigest;
import java.security.cert.CertificateException;
import java.security.cert.X509Certificate;
import java.util.HexFormat;
import java.util.function.Predicate;
import javax.net.ssl.KeyManagerFactory;
import javax.net.ssl.SSLContext;
import javax.net.ssl.SSLSocket;
import javax.net.ssl.TrustManager;
import javax.net.ssl.X509TrustManager;

public final class ControlChannel implements AutoCloseable {
    private final SSLSocket socket;
    private final DataInputStream input;
    private final DataOutputStream output;

    public static ControlChannel open(Socket transport, KeyStore identity, char[] password,
                                      String fingerprint, boolean receiver)
            throws GeneralSecurityException, IOException {
        byte[] expected;
        try {
            expected = HexFormat.of().parseHex(fingerprint);
            if (expected.length != 32) throw new CertificateException("Identidade inválida.");
        } catch (CertificateException | RuntimeException failure) {
            try { transport.close(); } catch (IOException closeError) { failure.addSuppressed(closeError); }
            throw failure;
        }
        return open(transport, identity, password, receiver,
                actual -> MessageDigest.isEqual(HexFormat.of().parseHex(actual), expected));
    }

    static ControlChannel open(Socket transport, KeyStore identity, char[] password,
                               boolean receiver, Predicate<String> authorize)
            throws GeneralSecurityException, IOException {
        try {
            var keys = KeyManagerFactory.getInstance(KeyManagerFactory.getDefaultAlgorithm());
            keys.init(identity, password);
            SSLContext context = SSLContext.getInstance("TLSv1.2");
            context.init(keys.getKeyManagers(), new TrustManager[] {new PinnedPeer(authorize)}, null);
            var socket = (SSLSocket) context.getSocketFactory().createSocket(
                    transport, "mouseDz", transport.getPort(), true);
            socket.setUseClientMode(!receiver);
            if (receiver) socket.setNeedClientAuth(true);
            socket.setEnabledProtocols(new String[] {"TLSv1.2"});
            socket.setTcpNoDelay(true);
            socket.setSoTimeout(60_000);
            socket.startHandshake();
            socket.setSoTimeout(10_000);
            return new ControlChannel(socket);
        } catch (GeneralSecurityException | IOException | RuntimeException failure) {
            try { transport.close(); } catch (IOException closeError) { failure.addSuppressed(closeError); }
            throw failure;
        }
    }

    private ControlChannel(SSLSocket socket) throws IOException {
        this.socket = socket;
        input = new DataInputStream(new BufferedInputStream(socket.getInputStream()));
        output = new DataOutputStream(new BufferedOutputStream(socket.getOutputStream()));
    }

    public InputPacket receive() throws IOException {
        return InputPacket.read(input);
    }

    String remoteAddress() { return socket.getInetAddress().getHostAddress(); }

    DataInputStream sharedInput() { return input; }

    DataOutputStream sharedOutput() { return output; }

    public synchronized void send(InputPacket packet) throws IOException {
        packet.write(output);
        output.flush();
    }

    @Override public void close() throws IOException {
        socket.close();
    }

    private record PinnedPeer(Predicate<String> authorize) implements X509TrustManager {
        @Override public void checkClientTrusted(X509Certificate[] chain, String authType)
                throws CertificateException {
            check(chain);
        }

        @Override public void checkServerTrusted(X509Certificate[] chain, String authType)
                throws CertificateException {
            check(chain);
        }

        @Override public X509Certificate[] getAcceptedIssuers() {
            return new X509Certificate[0];
        }

        private void check(X509Certificate[] chain) throws CertificateException {
            if (chain == null || chain.length == 0) throw new CertificateException("Identidade ausente.");
            try {
                byte[] actual = MessageDigest.getInstance("SHA-256").digest(chain[0].getEncoded());
                if (authorize.test(HexFormat.of().withUpperCase().formatHex(actual))) return;
            } catch (GeneralSecurityException failure) {
                throw new CertificateException("Falha ao verificar a identidade.", failure);
            }
            throw new CertificateException("A identidade do outro PC não corresponde ao convite.");
        }
    }
}
