using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
namespace MouseDz {
[DataContract] sealed class FileOffer {
 [DataMember]public string Id,Name,Digest;
 [DataMember]public long Size;
 [DataMember(EmitDefaultValue=false)]public bool Drag;
 public bool Valid(){Guid id;return Guid.TryParseExact(Id,"N",out id)&&ShareWire.SafeName(Name)&&Size>=0&&Size<=ShareWire.MaxFile&&Digest!=null&&Digest.Length==64&&Identity.Valid(Digest.ToUpperInvariant());}
}
sealed class ShareFrame {
 public byte Kind;public byte[] Data;public string TransferId;
 public ShareFrame(byte kind,byte[] data,string id=null){Kind=kind;Data=data??new byte[0];TransferId=id;}
}
static class ShareWire {
 public const long MaxFile=1024L*1024*1024;
 public const int MaxText=1024*1024,Chunk=32768,MaxFrame=MaxText+64;
 public static byte[] Json<T>(T value){using(var m=new MemoryStream()){new DataContractJsonSerializer(typeof(T)).WriteObject(m,value);return m.ToArray();}}
 public static T Parse<T>(byte[] data){using(var m=new MemoryStream(data))return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(m);}
 public static string Hash(byte[] bytes){using(var sha=SHA256.Create())return Hex(sha.ComputeHash(bytes));}
 public static string Hex(byte[] hash){return BitConverter.ToString(hash).Replace("-","").ToLowerInvariant();}
 public static bool SafeName(string name){
  if(string.IsNullOrWhiteSpace(name)||name.Length>180||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||name!=Path.GetFileName(name)||name=="."||name==".."||name.EndsWith(".")||name.EndsWith(" ")||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)return false;
  string stem=name.Split('.')[0].ToUpperInvariant();if(stem=="CON"||stem=="PRN"||stem=="AUX"||stem=="NUL")return false;
  if(stem.Length==4&&(stem.StartsWith("COM")||stem.StartsWith("LPT"))&&stem[3]>='1'&&stem[3]<='9')return false;return true;
 }
 public static byte[] Id(string id){Guid value;if(!Guid.TryParseExact(id,"N",out value))throw new IOException("Identificador inválido.");return value.ToByteArray();}
 public static string ReadId(byte[] data){if(data.Length<16)throw new IOException("Identificador ausente.");byte[] id=new byte[16];Buffer.BlockCopy(data,0,id,0,16);return new Guid(id).ToString("N");}
 public static void Write(Stream stream,ShareFrame frame){
  if(frame.Data.Length>MaxFrame)throw new IOException("Mensagem de compartilhamento excessiva.");
  byte[] bytes=new byte[5+frame.Data.Length];bytes[0]=frame.Kind;int length=frame.Data.Length;for(int i=0;i<4;i++)bytes[1+i]=(byte)(length>>(8*i));Buffer.BlockCopy(frame.Data,0,bytes,5,length);stream.Write(bytes,0,bytes.Length);
 }
 public static ShareFrame Read(Stream stream){
  byte[] header=Exact(stream,5);int length=header[1]|header[2]<<8|header[3]<<16|header[4]<<24;
  if(length<0||length>MaxFrame||header[0]>12)throw new IOException("Mensagem de compartilhamento inválida.");
  var frame=new ShareFrame(header[0],Exact(stream,length));
  if((frame.Kind==0&&length!=0)||(frame.Kind==1&&length!=2)||(frame.Kind==2&&length>MaxText)||(frame.Kind==3&&length>4096)||(frame.Kind>=4&&frame.Kind<=8&&frame.Kind!=5&&length!=16)||(frame.Kind==5&&(length<24||length>Chunk+24))||(frame.Kind>=9&&length>512)||(frame.Kind>=11&&length!=16))throw new IOException("Tamanho de mensagem inválido.");
  return frame;
 }
 static byte[] Exact(Stream stream,int count){byte[] data=new byte[count];int offset=0;while(offset<count){int n=stream.Read(data,offset,count-offset);if(n==0)throw new EndOfStreamException();offset+=n;}return data;}
}
sealed class FileReceive:IDisposable {
 readonly FileOffer offer;readonly string desired,temporary;FileStream file;SHA256 hash;long position;bool complete;
 public string Id{get{return offer.Id;}}public long Position{get{return position;}}
 public FileOffer Offer{get{return offer;}}
 public FileReceive(FileOffer offer,string destination){
  if(!offer.Valid())throw new IOException("Oferta inválida.");this.offer=offer;desired=Path.GetFullPath(destination);
  if(!ShareWire.SafeName(Path.GetFileName(desired)))throw new IOException("Nome de destino inválido.");
  temporary=Path.Combine(Path.GetDirectoryName(desired),"."+Guid.NewGuid().ToString("N")+".mousedz.part");
  try{file=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536);hash=SHA256.Create();}catch{Dispose();throw;}
 }
 public void Write(long offset,byte[] data,int start,int count){if(complete||file==null||offset!=position||count<0||count>ShareWire.Chunk||position+count>offer.Size)throw new IOException("Sequência ou tamanho do arquivo inválido.");file.Write(data,start,count);hash.TransformBlock(data,start,count,data,start);position+=count;}
 public string Finish(){
  if(position!=offer.Size)throw new IOException("Arquivo incompleto.");hash.TransformFinalBlock(new byte[0],0,0);if(ShareWire.Hex(hash.Hash)!=offer.Digest.ToLowerInvariant())throw new IOException("O arquivo recebido não passou na verificação de integridade.");
  file.Flush(true);file.Dispose();file=null;
  for(int i=0;i<1000;i++){string target=i==0?desired:Path.Combine(Path.GetDirectoryName(desired),Path.GetFileNameWithoutExtension(desired)+" ("+i+")"+Path.GetExtension(desired));try{File.Move(temporary,target);complete=true;return target;}catch(IOException){if(!File.Exists(target))throw;}}
  throw new IOException("Não foi possível escolher um nome livre.");
 }
 public void Dispose(){if(file!=null){try{file.Dispose();}catch(IOException){}file=null;}if(hash!=null){hash.Dispose();hash=null;}if(!complete&&!string.IsNullOrEmpty(temporary))try{File.Delete(temporary);}catch(IOException){}catch(UnauthorizedAccessException){}}
}
}
