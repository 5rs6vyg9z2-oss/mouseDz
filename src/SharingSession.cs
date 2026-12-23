using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
namespace MouseDz {
sealed class SharingSession:IDisposable {
 readonly SharingLink link;readonly object gate=new object();
 bool textAllowed,filesAllowed,peerText,peerFiles,negotiated;int disposed;FileOffer pending;FileReceive incoming;
 sealed class Outgoing {public string Id=Guid.NewGuid().ToString("N");public readonly ManualResetEvent Answer=new ManualResetEvent(false),Finished=new ManualResetEvent(false);public volatile bool Accepted,Canceled,AllSent,Success;}
 Outgoing outgoing;
 public event Action Changed;public event Action<string> TextReceived,Status,FileSaved;public event Action<FileOffer> FileOffered;
 public bool Negotiated{get{lock(gate)return negotiated;}}
 public bool IsClosed{get{return Volatile.Read(ref disposed)!=0;}}
 public bool Connected{get{return Volatile.Read(ref disposed)==0&&link.Connected;}}
 public bool PeerTextEnabled{get{lock(gate)return negotiated&&peerText;}}
 public bool PeerReceiveFilesEnabled{get{lock(gate)return negotiated&&peerFiles;}}
 public bool CanSendText{get{lock(gate)return Connected&&textAllowed&&peerText;}}
 public bool CanSendFile{get{lock(gate)return Connected&&peerFiles&&outgoing==null;}}
 public bool Busy{get{lock(gate)return outgoing!=null||incoming!=null||pending!=null;}}
 public SharingSession(SharingLink link,bool text,bool files){this.link=link;textAllowed=text;filesAllowed=files;link.Ready+=()=>{Caps();Notify();};link.Frame+=Receive;link.Error+=e=>Report("Compartilhamento interrompido: "+e);link.Closed+=()=>Dispose();}
 public void Start(){link.Start();}
 void Notify(){if(Changed!=null)Changed();}void Report(string message){if(Status!=null)Status(message);}
 void Caps(){byte[] options;lock(gate)options=new[]{(byte)(textAllowed?1:0),(byte)(filesAllowed?1:0)};link.Send(new ShareFrame(1,options));} public void RefreshOptions(){if(Connected)Caps();}
 public void SetOptions(bool text,bool files){lock(gate){textAllowed=text;filesAllowed=files;}if(!files)CancelIncoming();if(Connected)Caps();Notify();}
 public bool SendText(string text){try{byte[] bytes=new UTF8Encoding(false,true).GetBytes(text??"");if(!CanSendText||bytes.Length>ShareWire.MaxText)return false;return link.Send(new ShareFrame(2,bytes));}catch(EncoderFallbackException){return false;}}
 void Receive(ShareFrame frame){
  if(frame.Kind==1){if(frame.Data[0]>1||frame.Data[1]>1)throw new IOException("Opções inválidas.");lock(gate){peerText=frame.Data[0]==1;peerFiles=frame.Data[1]==1;negotiated=true;}Notify();return;}
  if(frame.Kind==2){bool enabled;lock(gate)enabled=textAllowed&&peerText;if(enabled&&TextReceived!=null)TextReceived(new UTF8Encoding(false,true).GetString(frame.Data));return;}
  if(frame.Kind==3){var offer=ShareWire.Parse<FileOffer>(frame.Data);if(offer==null||!offer.Valid())throw new IOException("Oferta de arquivo inválida.");bool accept;lock(gate){accept=filesAllowed&&pending==null&&incoming==null;if(accept)pending=offer;}if(!accept){link.Send(new ShareFrame(8,ShareWire.Id(offer.Id)));return;}Notify();if(FileOffered!=null)FileOffered(offer);else Reject(offer.Id);return;}
  string id=ShareWire.ReadId(frame.Data);
  if(frame.Kind==4){lock(gate){if(outgoing!=null&&outgoing.Id==id){outgoing.Accepted=true;outgoing.Answer.Set();}}return;}
  if(frame.Kind==7){lock(gate){if(outgoing!=null&&outgoing.Id==id&&outgoing.AllSent){outgoing.Success=true;outgoing.Finished.Set();}}return;}
  if(frame.Kind==8){lock(gate){if(outgoing!=null&&outgoing.Id==id){outgoing.Canceled=true;outgoing.Answer.Set();outgoing.Finished.Set();link.Cancel(id);}if(pending!=null&&pending.Id==id)pending=null;if(incoming!=null&&incoming.Id==id){incoming.Dispose();incoming=null;}}Report("Transferência cancelada ou recusada.");Notify();return;}
  try{
   string saved=null;lock(gate){if(incoming==null||incoming.Id!=id)return;if(frame.Kind==5)incoming.Write(BitConverter.ToInt64(frame.Data,16),frame.Data,24,frame.Data.Length-24);else if(frame.Kind==6){saved=incoming.Finish();incoming.Dispose();incoming=null;}}
   if(saved!=null){link.Send(new ShareFrame(7,ShareWire.Id(id)));Report("Arquivo recebido: "+Path.GetFileName(saved));if(FileSaved!=null)FileSaved(saved);Notify();}
  }catch(Exception e){CancelIncoming();Report("Arquivo descartado: "+e.Message);}
 }
 public bool HasOffer(string id){lock(gate)return pending!=null&&pending.Id==id;}
 public bool Accept(string id,string destination){try{lock(gate){if(disposed!=0||!filesAllowed||pending==null||pending.Id!=id)return false;incoming=new FileReceive(pending,destination);pending=null;}link.Send(new ShareFrame(4,ShareWire.Id(id)));Report("Recebendo arquivo…");Notify();return true;}catch(Exception e){Reject(id);Report("Não foi possível receber: "+e.Message);return false;}}
 public void Reject(string id){lock(gate){if(pending!=null&&pending.Id==id)pending=null;}link.Send(new ShareFrame(8,ShareWire.Id(id)));Notify();}
 public bool SendFile(string path){Outgoing state;lock(gate){if(!CanSendFile)return false;outgoing=state=new Outgoing();}Notify();new Thread(()=>SendFileWorker(path,state)){IsBackground=true}.Start();return true;}
 void SendFileWorker(string path,Outgoing state){try{
  using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536))using(var hash=SHA256.Create()){
   if(file.Length>ShareWire.MaxFile)throw new IOException("Limite por arquivo: 1 GB.");string name=Path.GetFileName(path);if(!ShareWire.SafeName(name))throw new IOException("Nome de arquivo não suportado.");
   Report("Preparando "+name+"…");byte[] buffer=new byte[ShareWire.Chunk];int count;
   while((count=file.Read(buffer,0,buffer.Length))>0){if(state.Canceled||disposed!=0)throw new OperationCanceledException();hash.TransformBlock(buffer,0,count,buffer,0);}hash.TransformFinalBlock(new byte[0],0,0);
   var offer=new FileOffer{Id=state.Id,Name=name,Size=file.Length,Digest=ShareWire.Hex(hash.Hash)};file.Position=0;
   if(!link.Send(new ShareFrame(3,ShareWire.Json(offer))))throw new IOException("Sem conexão.");Report("Aguardando o outro PC escolher onde salvar "+name+"…");
   if(!state.Answer.WaitOne(120000)||!state.Accepted||state.Canceled)throw new OperationCanceledException("Envio recusado ou sem resposta.");
   long offset=0;var clock=System.Diagnostics.Stopwatch.StartNew();
   while((count=file.Read(buffer,0,buffer.Length))>0){if(state.Canceled||disposed!=0)throw new OperationCanceledException();byte[] bytes=new byte[count+24];Buffer.BlockCopy(ShareWire.Id(state.Id),0,bytes,0,16);Buffer.BlockCopy(BitConverter.GetBytes(offset),0,bytes,16,8);Buffer.BlockCopy(buffer,0,bytes,24,count);if(!link.Send(new ShareFrame(5,bytes,state.Id),true))throw new IOException("Conexão perdida.");offset+=count;if(clock.ElapsedMilliseconds>=250){Report("Enviando "+name+": "+(file.Length==0?100:offset*100/file.Length)+"%");clock.Restart();}}
   state.AllSent=true;if(!link.Send(new ShareFrame(6,ShareWire.Id(state.Id),state.Id),true))throw new IOException("Conexão perdida.");
   if(!state.Finished.WaitOne(120000)||!state.Success||state.Canceled)throw new IOException("O recebimento não foi confirmado.");Report("Arquivo enviado: "+name);
  }
 }catch(Exception e){link.Cancel(state.Id);link.Send(new ShareFrame(8,ShareWire.Id(state.Id)));Report(e is OperationCanceledException?"Envio cancelado ou recusado.":"Falha no envio: "+e.Message);}
 finally{lock(gate){if(outgoing==state)outgoing=null;}state.Answer.Dispose();state.Finished.Dispose();Notify();}}
 void CancelIncoming(){string id=null;lock(gate){if(pending!=null){id=pending.Id;pending=null;}if(incoming!=null){id=incoming.Id;incoming.Dispose();incoming=null;}}if(id!=null)link.Send(new ShareFrame(8,ShareWire.Id(id)));Notify();}
 public void Cancel(){lock(gate){if(outgoing!=null){outgoing.Canceled=true;outgoing.Answer.Set();outgoing.Finished.Set();link.Cancel(outgoing.Id);link.Send(new ShareFrame(8,ShareWire.Id(outgoing.Id)));}}CancelIncoming();}
 public void Dispose(){if(Interlocked.Exchange(ref disposed,1)!=0)return;lock(gate){if(outgoing!=null){outgoing.Canceled=true;outgoing.Answer.Set();outgoing.Finished.Set();}if(incoming!=null){incoming.Dispose();incoming=null;}pending=null;}link.Dispose();Notify();}
}
}
