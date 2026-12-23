using System;
using System.IO;
using System.Runtime.Serialization;
namespace MouseDz {
// The physical button may be released while the destination is starting OLE.
// Keep exactly one release until the remote drag loop is ready.
sealed class DragReleaseLatch {
 bool waiting,released;
 public void Begin(){waiting=true;released=false;}
 public bool HoldRelease(){if(!waiting)return false;released=true;return true;}
 public bool Running(){waiting=false;bool result=released;released=false;return result;}
 public void Reset(){waiting=released=false;}
}
[DataContract] sealed class DragStart {
 [DataMember] public string Id;
 [DataMember] public int Edge,Y;
 [DataMember] public bool LocalInput;
 public bool Valid(){Guid id;return Guid.TryParseExact(Id,"N",out id)&&(Edge==0||Edge==1)&&Y>=0&&Y<=10000;}
}
[DataContract] sealed class DragResult {
 [DataMember] public string Id;
 [DataMember] public bool Copied;
 public bool Valid(){Guid id;return Guid.TryParseExact(Id,"N",out id);}
}
// Each staged file lives in its own directory; peer paths are never accepted.
static class DragStorage {
 static readonly object gate=new object();
 internal const long Quota=2L*1024*1024*1024;
 internal static string Root{get{return Path.Combine(Identity.Folder,"drag-staging");}}
 internal static string Reserve(FileOffer offer){lock(gate){
  if(!offer.Valid()||!offer.Drag)throw new IOException("Oferta de arraste inválida.");
  Directory.CreateDirectory(Root);if((File.GetAttributes(Root)&FileAttributes.ReparsePoint)!=0)throw new IOException("Pasta de preparação inválida.");
  long used=0;int folders=0;
  foreach(string dir in Directory.GetDirectories(Root)){
   Guid id;if(!Guid.TryParseExact(Path.GetFileName(dir),"N",out id)||(File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)continue;
   folders++;foreach(string file in Directory.GetFiles(dir)){
    var info=new FileInfo(file);if((info.Attributes&FileAttributes.ReparsePoint)!=0)continue;
    if(info.LastWriteTimeUtc<DateTime.UtcNow.AddHours(-24)){try{info.Delete();}catch(IOException){}catch(UnauthorizedAccessException){}}
    info.Refresh();if(info.Exists)used+=info.Length;
   }
   if(Directory.GetFileSystemEntries(dir).Length==0)try{Directory.Delete(dir);folders--;}catch(IOException){}
  }
  if(used+offer.Size>Quota||folders>=128)throw new IOException("A preparação de arrastes atingiu o limite do cache. Aguarde a limpeza automática.");
  if(new DriveInfo(Path.GetPathRoot(Root)).AvailableFreeSpace<offer.Size+64L*1024*1024)throw new IOException("Espaço insuficiente para preparar o arquivo.");
  string folder=Path.Combine(Root,Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
  return Path.Combine(folder,offer.Name);
 }}
 internal static void Discard(string path){lock(gate){
  if(string.IsNullOrEmpty(path))return;
  string full=Path.GetFullPath(path),folder=Path.GetDirectoryName(full);Guid id;
  if(!string.Equals(Path.GetDirectoryName(folder),Path.GetFullPath(Root),StringComparison.OrdinalIgnoreCase)||!Guid.TryParseExact(Path.GetFileName(folder),"N",out id))return;
  try{if((File.GetAttributes(Root)&FileAttributes.ReparsePoint)!=0||(File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)return;if(File.Exists(full))File.Delete(full);if(Directory.GetFileSystemEntries(folder).Length==0)Directory.Delete(folder);}catch(IOException){}catch(UnauthorizedAccessException){}
 }}
}
}
