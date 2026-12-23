using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
namespace MouseDz {
static class SharingClipboard {
 const string Marker="mouseDz.SharedText.v1";
 public static bool Ignore(IDataObject data){return data.GetDataPresent(Marker,false)||data.GetDataPresent(DataFormats.FileDrop,false);}
 public static DataObject Received(string text){var data=new DataObject();data.SetData(DataFormats.UnicodeText,false,text);data.SetData(Marker,false,"1");return data;}
}
sealed partial class MainForm {
 const int SharingPort=48766;
 readonly CheckBox shareText=new CheckBox(),receiveFiles=new CheckBox();
 readonly Button sendFile=new ThemedButton(),cancelFile=new ThemedButton();
 readonly Label sharingStatus=new Label();
 readonly System.Windows.Forms.Timer shareRetryTimer=new System.Windows.Forms.Timer(),shareClipboardTimer=new System.Windows.Forms.Timer();
 volatile SharingSession sharing;TcpListener shareListener;volatile TcpClient sharePending;int shareGeneration;
 bool shareServer;string shareAddress,shareFingerprint,lastSentText;int outboundReading,remoteWriting;string remoteText;
 bool clipboardRegistered,sharingWasConnected;int shareAcceptPending;
 [DllImport("user32.dll")]static extern bool AddClipboardFormatListener(IntPtr window);
 [DllImport("user32.dll")]static extern bool RemoveClipboardFormatListener(IntPtr window);
 protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);clipboardRegistered=AddClipboardFormatListener(Handle);}
 protected override void OnHandleDestroyed(EventArgs e){if(clipboardRegistered)RemoveClipboardFormatListener(Handle);clipboardRegistered=false;base.OnHandleDestroyed(e);}
 protected override void WndProc(ref Message m){if(m.Msg==0x031D && !closing && shareClipboardTimer!=null && shareText.Checked){shareClipboardTimer.Stop();shareClipboardTimer.Start();}base.WndProc(ref m);}
 void BuildSharingPage(){
  var p=CardLayout(pages[3]);p.Controls.Add(TextLabel("Copiar, colar e enviar",19,true,Theme.Text));p.Controls.Add(Paragraph("Disponível entre computadores pareados com mouseDz 0.3.0 ou superior. O canal de transferência é separado do canal do mouse."));
  shareText.Text="Sincronizar textos copiados entre os PCs";shareText.AutoSize=true;shareText.ForeColor=Theme.Text;shareText.Checked=preferences.ShareText;shareText.Margin=new Padding(0,8,0,4);p.Controls.Add(shareText);
  p.Controls.Add(Paragraph("Ao ativar nos dois lados, textos copiados serão enviados automaticamente ao PC conectado. Pause esta opção antes de copiar dados que queira manter somente neste computador."));
  receiveFiles.Text="Permitir pedidos de recebimento de arquivos";receiveFiles.AutoSize=true;receiveFiles.ForeColor=Theme.Text;receiveFiles.Checked=preferences.ReceiveFiles;receiveFiles.Margin=new Padding(0,4,0,8);p.Controls.Add(receiveFiles);
  p.Controls.Add(Paragraph("Cada arquivo precisa ser aceito no receptor, que escolhe onde salvar. Até 1 GB por arquivo, um envio por vez. Arquivos existentes não são substituídos."));
  sendFile.Text="Enviar arquivo…";StyleButton(sendFile,true);cancelFile.Text="Cancelar transferência";StyleButton(cancelFile,false);p.Controls.Add(Actions(sendFile,cancelFile));
  sharingStatus.AutoSize=true;sharingStatus.MaximumSize=new System.Drawing.Size(740,0);sharingStatus.ForeColor=Theme.Violet;sharingStatus.Margin=new Padding(0,12,0,10);sharingStatus.Text="Conecte os computadores para compartilhar.";p.Controls.Add(sharingStatus);
  shareText.CheckedChanged+=(s,e)=>{preferences.ShareText=shareText.Checked;lastSentText=null;SavePreferences();var current=sharing;if(current!=null)current.SetOptions(shareText.Checked,receiveFiles.Checked);RefreshSharing();};
  receiveFiles.CheckedChanged+=(s,e)=>{preferences.ReceiveFiles=receiveFiles.Checked;SavePreferences();var current=sharing;if(current!=null)current.SetOptions(shareText.Checked,receiveFiles.Checked);RefreshSharing();};
  sendFile.Click+=(s,e)=>{var current=sharing;if(current==null||!current.CanSendFile){sharingStatus.Text="Ative o recebimento de arquivos na aba Compartilhar do outro PC.";return;}using(var dialog=new OpenFileDialog{Title="Enviar arquivo ao computador conectado",Multiselect=false,CheckFileExists=true}){if(dialog.ShowDialog(this)==DialogResult.OK&&!current.SendFile(dialog.FileName))sharingStatus.Text="Já existe um envio ou o outro PC não está pronto.";}};
  cancelFile.Click+=(s,e)=>{var current=sharing;if(current!=null)current.Cancel();};
  shareRetryTimer.Interval=5000;shareRetryTimer.Tick+=(s,e)=>TrySharing();shareRetryTimer.Start();shareClipboardTimer.Interval=150;shareClipboardTimer.Tick+=(s,e)=>{shareClipboardTimer.Stop();SendClipboardText();};RefreshSharing();
 }
 void RefreshSharing(){var current=sharing;sendFile.Enabled=current!=null&&current.CanSendFile;cancelFile.Enabled=current!=null&&current.Busy;}
 void StartSharing(Connection control,bool server){StopSharing();shareServer=server;shareAddress=control.RemoteAddress;shareFingerprint=control.PeerFingerprint;TrySharing();}
 void StopSharing(){Interlocked.Increment(ref shareGeneration);shareAddress=shareFingerprint=null;lastSentText=null;Interlocked.Exchange(ref remoteText,null);if(shareListener!=null){shareListener.Stop();shareListener=null;}if(sharePending!=null){try{sharePending.Close();}catch{}sharePending=null;}var current=sharing;sharing=null;sharingWasConnected=false;if(current!=null)current.Dispose();}
 void TrySharing(){
  if(closing||string.IsNullOrEmpty(shareFingerprint)||sharing!=null||sharePending!=null)return;int run=shareGeneration;string pin=shareFingerprint;
  if(shareServer){
   if(shareListener!=null)return;
   try{shareListener=new TcpListener(IPAddress.Any,SharingPort);shareListener.Start(2);var listener=shareListener;
    new Thread(()=>{while(!closing&&run==shareGeneration){try{var tcp=listener.AcceptTcpClient();if(sharing!=null||Interlocked.CompareExchange(ref shareAcceptPending,1,0)!=0){tcp.Close();continue;}UI(()=>{try{if(run!=shareGeneration||sharing!=null){tcp.Close();return;}AttachSharing(tcp,pin,true,run);}finally{Interlocked.Exchange(ref shareAcceptPending,0);}});}catch(SocketException){break;}catch(ObjectDisposedException){break;}}}){IsBackground=true}.Start();
   }catch(Exception e){if(shareListener!=null)shareListener.Stop();shareListener=null;sharingStatus.Text="Não foi possível abrir o canal de arquivos: "+e.Message;}
  }else{
   var tcp=new TcpClient();sharePending=tcp;string address=shareAddress;
   new Thread(()=>{try{var result=tcp.BeginConnect(address,SharingPort,null,null);using(result.AsyncWaitHandle){if(!result.AsyncWaitHandle.WaitOne(2500))throw new IOException("Tempo limite.");tcp.EndConnect(result);}UI(()=>{if(sharePending==tcp)sharePending=null;if(run!=shareGeneration){tcp.Close();return;}AttachSharing(tcp,pin,false,run);});}
    catch{tcp.Close();UI(()=>{if(sharePending==tcp)sharePending=null;if(run==shareGeneration)sharingStatus.Text="Aguardando o canal de compartilhamento. Atualize os dois PCs para 0.3.0 e permita TCP 48766 na rede privada.";});}}){IsBackground=true}.Start();
  }
 }
 void AttachSharing(TcpClient tcp,string pin,bool server,int run){
  var current=new SharingSession(new SharingLink(tcp,cert,pin,server),shareText.Checked,receiveFiles.Checked);sharing=current;
  current.Changed+=()=>UI(()=>{if(sharing!=current)return;RefreshSharing();if(current.IsClosed){sharing=null;sharingWasConnected=false;sharingStatus.Text="Compartilhamento desconectado; aguardando reconexão.";}else if(current.Connected&&!sharingWasConnected){sharingWasConnected=true;sharingStatus.Text="Canal protegido conectado. Ative as opções desejadas nos dois PCs.";}});
  current.Status+=message=>UI(()=>{if(sharing==current){sharingStatus.Text=message;RefreshSharing();}});
  current.TextReceived+=text=>{if(run!=shareGeneration)return;Interlocked.Exchange(ref remoteText,text);ApplyRemoteClipboard(current,run);};
  current.FileOffered+=offer=>UI(()=>{
   if(sharing!=current||!receiveFiles.Checked){current.Reject(offer.Id);return;}if(!current.HasOffer(offer.Id))return;
   Show();WindowState=FormWindowState.Normal;Activate();ShowPage(3);
   using(var dialog=new SaveFileDialog{Title="Salvar arquivo recebido — arquivos existentes serão preservados",FileName=offer.Name,OverwritePrompt=false,InitialDirectory=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),Filter="Todos os arquivos (*.*)|*.*"}){
    if(dialog.ShowDialog(this)!=DialogResult.OK){current.Reject(offer.Id);return;}string destination=dialog.FileName;new Thread(()=>current.Accept(offer.Id,destination)){IsBackground=true}.Start();
   }
  });
  current.FileSaved+=path=>UI(()=>{if(sharing==current){sharingStatus.Text="Recebido em: "+path;RefreshSharing();}});
  current.Start();
 }
 void SendClipboardText(){
  var current=sharing;if(current==null||!current.CanSendText||Interlocked.CompareExchange(ref outboundReading,1,0)!=0)return;int run=shareGeneration;
  var worker=new Thread(()=>{try{var data=Clipboard.GetDataObject();if(data==null||SharingClipboard.Ignore(data))return;string text=data.GetData(DataFormats.UnicodeText,true) as string;if(text==null)return;if(Encoding.UTF8.GetByteCount(text)>ShareWire.MaxText){UI(()=>sharingStatus.Text="Texto maior que 1 MB não enviado.");return;}if(run==shareGeneration&&sharing==current&&text!=lastSentText&&current.SendText(text))lastSentText=text;}catch(ExternalException){}finally{Interlocked.Exchange(ref outboundReading,0);}});worker.IsBackground=true;worker.SetApartmentState(ApartmentState.STA);worker.Start();
 }
 void ApplyRemoteClipboard(SharingSession current,int run){
  if(Interlocked.CompareExchange(ref remoteWriting,1,0)!=0)return;
  var worker=new Thread(()=>{try{while(run==shareGeneration&&sharing==current&&current.CanSendText){string text=Interlocked.Exchange(ref remoteText,null);if(text==null)break;var data=SharingClipboard.Received(text);Clipboard.SetDataObject(data,true,5,80);}}catch(ExternalException){UI(()=>sharingStatus.Text="O texto chegou, mas o clipboard está ocupado. Copie novamente no outro PC.");}finally{Interlocked.Exchange(ref remoteWriting,0);if(remoteText!=null&&run==shareGeneration)ApplyRemoteClipboard(current,run);}});worker.IsBackground=true;worker.SetApartmentState(ApartmentState.STA);worker.Start();
 }
}
}
