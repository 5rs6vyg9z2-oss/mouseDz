package mousedz;

import com.google.gson.Gson;
import java.io.*;
import java.net.*;
import java.nio.*;
import java.nio.file.*;
import java.security.*;
import java.util.*;
import java.util.concurrent.*;
import java.util.zip.*;

public class DefensiveChecks {
    static Path root;
    static final char[] pass = "changeit".toCharArray();
    static final String loop = "127.0.0.1";
    static final InputPacket beat = new InputPacket(0,0,0,0);
    static DesktopIdentity client, server;
    static void check(boolean b) { if (!b) throw new AssertionError(); }
    static void ok(String test) { System.out.println("PASS "+test); }
    static String hash(byte[] data) throws Exception {
        return HexFormat.of().formatHex(MessageDigest.getInstance("SHA-256").digest(data));
    }
    static DesktopIdentity identity(String name) throws Exception {
        var ks=KeyStore.getInstance(root.resolve(name+".p12").toFile(),pass);
        return new DesktopIdentity(ks,pass,hash(ks.getCertificate("fixture").getEncoded()));
    }
    static ServerSocket listen() throws Exception {
        var s=new ServerSocket(0,1,InetAddress.getByName(loop));
        s.setSoTimeout(5000);
        return s;
    }
    static IOException exchange(Socket s, KeyStore keys, String expected, boolean receiver) throws Exception {
        try(s; var ch=ControlChannel.open(s,keys,pass,expected,receiver)){
            if(receiver){check(beat.equals(ch.receive()));ch.send(beat);}
            else {ch.send(beat);check(beat.equals(ch.receive()));}
            return null;
        } catch (IOException rejected) {return rejected;}
    }
    static void tls(int mode) throws Exception {
        try(var s=listen()){
            var remote=new FutureTask<IOException>(() -> exchange(s.accept(),server.keys(),
                    mode==2 ? server.fingerprint():client.fingerprint(),true));
            Thread.ofPlatform().daemon().start(remote);
            var keys=client.keys();
            if(mode==3){keys=KeyStore.getInstance("PKCS12");keys.load(null,pass);}
            IOException a=exchange(new Socket(loop,s.getLocalPort()),keys,
                    mode==1?client.fingerprint():server.fingerprint(),false);
            IOException b=remote.get(7,TimeUnit.SECONDS);
            if(mode==0){check(a==null && b==null);}
            else {
                check(a!=null && b!=null);
                IOException validator=mode==1?a:b;
                check(validator instanceof javax.net.ssl.SSLHandshakeException);
                boolean expected=false;
                for(Throwable cause=validator;cause!=null;cause=cause.getCause()){
                    if(mode==3) expected |= String.valueOf(cause.getMessage()).contains("Empty client certificate chain");
                    else expected |= cause instanceof java.security.cert.CertificateException
                            && String.valueOf(cause.getMessage()).contains("identidade do outro PC");
                }
                if(!expected) throw validator;
                System.out.println("mode="+mode+" client="+a.getClass().getSimpleName()
                        +" server="+b.getClass().getSimpleName()+" validator cause verified");
            }
            ok(List.of("mutual TLS + heartbeat","wrong server pin rejected",
                "wrong client pin rejected","missing client certificate rejected").get(mode));
        }
    }
    static void frame(ControlChannel c,int kind,byte... data)throws Exception {
        var out=c.sharedOutput();
        out.writeByte(kind);out.writeInt(Integer.reverseBytes(data.length));out.write(data);out.flush();
    }
    static void permissions()throws Exception {
        var seen=new LinkedBlockingQueue<String>();
        try(var s=listen();var t=new TextSharing(true,seen::add,()->{})){
            t.start(client,server.fingerprint(),loop,false,s.getLocalPort());
            try(var peer=ControlChannel.open(s.accept(),server.keys(),pass,client.fingerprint(),true)){
                byte[] enabled={1,1},disabled={0,0};
                frame(peer,1,enabled);frame(peer,2,(byte)'A');
                check("A".equals(seen.poll(3,TimeUnit.SECONDS)) && t.ready() && t.files.canSend());
                ok("negotiated text callback and remote file permission");
                t.allow(false);check(!t.ready());
                frame(peer,2,(byte)'B');frame(peer,1,disabled);
                long deadline=System.nanoTime()+3_000_000_000L;
                while(t.files.canSend() && System.nanoTime()<deadline)Thread.sleep(10);
                check(!t.files.canSend() && seen.isEmpty());
                ok("local text revocation and remote file revocation");
                t.allow(true);check(!t.ready());
                frame(peer,2,(byte)'C');frame(peer,1,enabled);frame(peer,2,(byte)'D');
                check("D".equals(seen.poll(3,TimeUnit.SECONDS)) && seen.isEmpty() && t.ready());
                ok("remote text revocation followed by new consent");
            }
        }
    }
    static void transfer(int mode)throws Exception {
        Path dir=Files.createTempDirectory(root,"transfer-");
        Path target=dir.resolve("sample.bin");
        byte[] content={5,4,3,2,1};
        String id="1".repeat(32);
        var reply=new LinkedBlockingQueue<Integer>();
        var offer=new SharingFiles.Offer(id,"sample.bin",content.length,mode==1?"0".repeat(64):hash(content),false);
        try(var files=new SharingFiles((kind,data)->reply.add(kind),
                o->CompletableFuture.completedFuture(target),msg->{})){
            files.allow(true);
            files.receive(3,new Gson().toJson(offer).getBytes(java.nio.charset.StandardCharsets.UTF_8));
            check(Integer.valueOf(4).equals(reply.poll(3,TimeUnit.SECONDS)));
            byte[] wire=SharingFiles.wireId(id);
            files.receive(5,ByteBuffer.allocate(24+content.length).order(ByteOrder.LITTLE_ENDIAN)
                    .put(wire).putLong(0).put(content).array());
            if(mode==2)files.allow(false);
            files.receive(6,wire);
            check(Integer.valueOf(mode==0?7:8).equals(reply.poll(3,TimeUnit.SECONDS)));
            check(!files.busy());
            if(mode==0)check(Arrays.equals(content,Files.readAllBytes(target)));
            else try(var list=Files.list(dir)){check(list.findAny().isEmpty());}
            ok(List.of("valid file exact bytes","digest mismatch discards temporary file",
                    "revocation before completion cancels file").get(mode));
        }
    }
    static byte[] archive(String... entries)throws Exception{
        var bytes=new ByteArrayOutputStream();
        try(var z=new ZipOutputStream(bytes)){
            for(String entry:entries){
                z.putNextEntry(new ZipEntry(entry));z.write(1);z.closeEntry();
            }
        }
        return bytes.toByteArray();
    }
    static void reject(String label,String version,byte[] bytes,String sha,String reason)throws Exception{
        var dir=Files.createTempDirectory(root,"update-");
        try{
            DesktopUpdates.stage(dir,version,bytes,"sha256:"+sha);throw new AssertionError(label);
        }catch(IOException ex){
            check(ex.getMessage().startsWith(reason));
            try(var paths=Files.walk(dir)){
                check(paths.noneMatch(p->Set.of("version.txt","active-java.txt","ready.txt").contains(p.getFileName().toString())));
            }
        }
        ok(label);
    }
    static String nextVersion() {
        var current = DesktopUpdates.VERSION.split("\\.");
        return current[0]+"."+current[1]+"."+(Integer.parseInt(current[2])+1);
    }
    static void updates(Path pkg, String expectedHash)throws Exception{
        var dir=Files.createTempDirectory(root,"stage-");
        byte[] data=Files.readAllBytes(pkg);
        String sha=hash(data), next=nextVersion();
        check(sha.equalsIgnoreCase(expectedHash));
        var result=DesktopUpdates.stage(dir,next,data,"sha256:"+sha);
        var staged=dir.resolve("updates-java").resolve(result.token());
        check(Files.readString(staged.resolve("version.txt")).equals(next));
        for(var name:List.of("mouseDz.jar","lib/jna-5.18.1.jar","lib/jna-platform-5.18.1.jar","lib/gson-2.13.2.jar"))
            check(Files.mismatch(staged.resolve(name),pkg.getParent().resolve(name))==-1);
        ok("offline staging with test version and exact application bytes");
        String reason="A atualiza";
        reject("same version",DesktopUpdates.VERSION,data,sha,reason);
        reject("older version","0.0.0",data,sha,reason);
        reject("invalid version","invalid",data,sha,reason);
        reject("incorrect package digest",next,data,"0".repeat(64),reason);
        byte[] big=new byte[20*1024*1024+1];
        reject("input size 20 MiB plus one",next,big,hash(big),reason);
        byte[] missing=archive("mouseDz.jar");
        reject("missing libraries",next,missing,hash(missing),"Biblioteca");
        byte[] extra=archive("notes.txt");
        reject("unlisted entry",next,extra,hash(extra),"Estrutura");
    }
    public static void main(String[] args)throws Exception {
        if(args.length!=3) throw new IllegalArgumentException("Informe perfil de teste, pacote e SHA-256.");
        root=Path.of(System.getProperty("user.home"));
        check(root.equals(Path.of(args[0]).toAbsolutePath().normalize()));
        client=identity("client"); server=identity("server");
        check(!client.fingerprint().equals(server.fingerprint()));
        for(int i=0;i<4;i++)tls(i);
        permissions();
        for(int i=0;i<3;i++)transfer(i);
        updates(Path.of(args[1]),args[2]);
    }
}
