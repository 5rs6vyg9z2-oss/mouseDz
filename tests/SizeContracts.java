package mousedz;

import java.io.*;
import java.nio.file.*;
import java.util.*;
import java.util.zip.*;

public class SizeContracts {
    // Synthetic files only, never launch a staged package.
    static byte[] fixture(int total) throws IOException {
        var out=new ByteArrayOutputStream();
        var random=new Random(42);
        try(var zip=new ZipOutputStream(out)){
            for(String name:List.of("lib/jna-1.jar","lib/jna-platform-1.jar","lib/gson-1.jar")){
                zip.putNextEntry(new ZipEntry(name));zip.write(1);zip.closeEntry();
            }
            zip.putNextEntry(new ZipEntry("mouseDz.jar"));
            byte[] block=new byte[8192];
            for(int remaining=total-3;remaining>0;remaining-=block.length){
                random.nextBytes(block);
                for(int i=0;i<block.length;i++)block[i]&=63;
                zip.write(block,0,Math.min(remaining,block.length));
            }
            zip.closeEntry();
        }
        return out.toByteArray();
    }
    public static void main(String[] args)throws Exception{
        var root=Path.of(System.getProperty("user.home"));
        DefensiveChecks.check(args.length==1 && root.equals(Path.of(args[0]).toAbsolutePath().normalize()));
        DefensiveChecks.root=root;
        int limit=20*1024*1024;
        for(int delta=0;delta<=1;delta++){
            byte[] bytes=fixture(limit+delta);
            DefensiveChecks.check(bytes.length<limit);
            System.out.println("archive bytes="+bytes.length+" expanded="+(limit+delta));
            String sha=DefensiveChecks.hash(bytes);
            if(delta==0){
                var dir=Files.createTempDirectory(root,"size-");
                var result=DesktopUpdates.stage(dir,DefensiveChecks.nextVersion(),bytes,"sha256:"+sha);
                var jar=dir.resolve("updates-java").resolve(result.token()).resolve("mouseDz.jar");
                DefensiveChecks.check(Files.size(jar)==limit-3);
                DefensiveChecks.ok("expanded 20 MiB accepted by staging");
            } else {
                DefensiveChecks.reject("expanded 20 MiB plus one rejected",DefensiveChecks.nextVersion(),bytes,sha,"Conte");
            }
        }
        for(long size:new long[]{-1,0,SharingFiles.MAX_FILE,SharingFiles.MAX_FILE+1}){
            var offer=new SharingFiles.Offer("A".repeat(32),"sample.bin",size,"0".repeat(64),false);
            DefensiveChecks.check(offer.valid()==(size>=0 && size<=1073741824L));
            DefensiveChecks.ok("offer size "+size);
        }
        var inv=new Invite("fixture",List.of("127.0.0.1"),"AB".repeat(32));
        String exact=" ".repeat(8192-inv.encode().length())+inv.encode();
        DefensiveChecks.check(Invite.parse(exact).orElseThrow().equals(inv));
        DefensiveChecks.check(Invite.parse(" "+exact).isEmpty());
        DefensiveChecks.ok("same invite at 8192 and 8193 characters");
    }
}
