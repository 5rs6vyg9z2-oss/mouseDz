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
 DragCoordinator dragDrop;
 const int SharingPort=48766;
 readonly CheckBox shareText=new CheckBox(),receiveFiles=new CheckBox();
 readonly Button sendFile=new ThemedButton(),cancelFile=new ThemedButton();
 readonly Label sharingStatus=new Label(),sharingCapabilities=new Label();
 readonly System.Windows.Forms.Timer shareRetryTimer=new System.Windows.Forms.Timer(),shareClipboardTimer=new System.Windows.Forms.Timer(),remoteClipboardTimer=new System.Windows.Forms.Timer(),clipboardMonitorTimer=new System.Windows.Forms.Timer();
 volatile SharingSession sharing;TcpListener shareListener;volatile TcpClient sharePending;int shareGeneration;
 bool shareServer;string shareAddress,shareFingerprint;int outboundReading,remoteWriting;string remoteText;
 bool clipboardRegistered,clipboardReadRequested;int shareAcceptPending;uint observedClipboardSequence;
 [DllImport("user32.dll")]static extern uint GetClipboardSequenceNumber();
 [DllImport("user32.dll")]static extern bool AddClipboardFormatListener(IntPtr window);
 [DllImport("user32.dll")]static extern bool RemoveClipboardFormatListener(IntPtr window);
 const int DwmWindowCornerPreference=33;
 const int DwmWindowBorderColor=34;
 const int DwmRoundCorners=2;
 [DllImport("dwmapi.dll")]
 static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
 protected override void OnHandleCreated(EventArgs e){
  base.OnHandleCreated(e);
  clipboardRegistered=AddClipboardFormatListener(Handle);
  int darkTitle=1;
  if(DwmSetWindowAttribute(Handle,20,ref darkTitle,sizeof(int))!=0)
   DwmSetWindowAttribute(Handle,19,ref darkTitle,sizeof(int));
  int caption=System.Drawing.ColorTranslator.ToWin32(Theme.Sidebar);
  int captionText=System.Drawing.ColorTranslator.ToWin32(Theme.Text);
  DwmSetWindowAttribute(Handle,35,ref caption,sizeof(int));
  DwmSetWindowAttribute(Handle,36,ref captionText,sizeof(int));
  int corners=DwmRoundCorners;
  DwmSetWindowAttribute(Handle,DwmWindowCornerPreference,ref corners,sizeof(int));
  int border=System.Drawing.ColorTranslator.ToWin32(Theme.Border);
  DwmSetWindowAttribute(Handle,DwmWindowBorderColor,ref border,sizeof(int));
 }
 protected override void OnHandleDestroyed(EventArgs e){if(clipboardRegistered)RemoveClipboardFormatListener(Handle);clipboardRegistered=false;base.OnHandleDestroyed(e);}
 protected override void WndProc(ref Message m){if(m.Msg==0x031D && !closing && shareClipboardTimer!=null)ObserveClipboard();base.WndProc(ref m);}
 void ObserveClipboard(){uint sequence=GetClipboardSequenceNumber();if(sequence==observedClipboardSequence)return;observedClipboardSequence=sequence;if(shareText.Checked){clipboardReadRequested=true;QueueClipboardRead();}}
 void BuildSharingPage(){
  var p=CardLayout(pages[3]);p.Controls.Add(TextLabel("Copiar, colar e enviar",19,true,Theme.Text));p.Controls.Add(Paragraph("Disponível entre computadores pareados com mouseDz 0.3.0 ou superior. O canal de transferência é separado do canal do mouse."));
  shareText.Text="Sincronizar textos copiados entre os PCs";shareText.AutoSize=true;shareText.ForeColor=Theme.Text;shareText.Checked=preferences.ShareText;shareText.Margin=new Padding(0,8,0,4);p.Controls.Add(shareText);
  p.Controls.Add(Paragraph("Ao ativar nos dois lados, textos copiados serão enviados automaticamente ao PC conectado. Pause esta opção antes de copiar dados que queira manter somente neste computador."));
  receiveFiles.Text="Permitir pedidos de recebimento de arquivos";receiveFiles.AutoSize=true;receiveFiles.ForeColor=Theme.Text;receiveFiles.Checked=preferences.ReceiveFiles;receiveFiles.Margin=new Padding(0,4,0,8);p.Controls.Add(receiveFiles);
  p.Controls.Add(Paragraph("O botão Enviar arquivo pede um destino no receptor. No arraste entre telas, o arquivo é preparado automaticamente num cache privado antes de você soltá-lo no destino. Até 1 GB por arquivo, um envio por vez. O original é preservado."));
  p.Controls.Add(Paragraph("Arraste entre telas: com a 0.3.6 nos dois PCs, leve um arquivo local até a faixa verde na borda. Mantenha pressionado enquanto ele é preparado; o cursor atravessa e você solta numa pasta ou na área de trabalho do outro PC. O original é preservado. Um arquivo por vez, até 1 GB; pastas precisam de ZIP. Para voltar, use o mesmo mouse no outro PC e arraste até a borda de retorno."));
  sendFile.Text="Enviar arquivo…";StyleButton(sendFile,true);cancelFile.Text="Cancelar transferência";StyleButton(cancelFile,false);p.Controls.Add(Actions(sendFile,cancelFile));
  sharingCapabilities.AutoSize=true;sharingCapabilities.MaximumSize=new System.Drawing.Size(740,0);sharingCapabilities.ForeColor=Theme.Text;sharingCapabilities.Margin=new Padding(0,12,0,4);p.Controls.Add(sharingCapabilities);
  sharingStatus.AutoSize=true;sharingStatus.MaximumSize=new System.Drawing.Size(740,0);sharingStatus.ForeColor=Theme.Violet;sharingStatus.Margin=new Padding(0,4,0,10);sharingStatus.Text="Conecte os computadores para compartilhar.";p.Controls.Add(sharingStatus);
  shareText.CheckedChanged+=(s,e)=>{preferences.ShareText=shareText.Checked;if(!shareText.Checked){clipboardReadRequested=false;Interlocked.Exchange(ref remoteText,null);remoteClipboardTimer.Stop();}SavePreferences();var current=sharing;if(current!=null)current.SetOptions(shareText.Checked,receiveFiles.Checked);RefreshSharing();};
  receiveFiles.CheckedChanged+=(s,e)=>{preferences.ReceiveFiles=receiveFiles.Checked;SavePreferences();var current=sharing;if(current!=null)current.SetOptions(shareText.Checked,receiveFiles.Checked);RefreshSharing();};
  sendFile.Click+=(s,e)=>{var current=sharing;if(current==null||!current.CanSendFile){sharingStatus.Text="Ative o recebimento de arquivos na aba Compartilhar do outro PC.";return;}using(var dialog=new OpenFileDialog{Title="Enviar arquivo ao computador conectado",Multiselect=false,CheckFileExists=true}){if(dialog.ShowDialog(this)==DialogResult.OK&&!current.SendFile(dialog.FileName))sharingStatus.Text="Já existe um envio ou o outro PC não está pronto.";}};
  cancelFile.Click+=(s,e)=>{if(dragDrop!=null&&dragDrop.Busy){dragDrop.Cancel();return;}var current=sharing;if(current!=null)current.Cancel();};
  shareRetryTimer.Interval=5000;shareRetryTimer.Tick+=(s,e)=>TrySharing();shareRetryTimer.Start();shareClipboardTimer.Interval=100;shareClipboardTimer.Tick+=(s,e)=>{shareClipboardTimer.Stop();SendClipboardText();};remoteClipboardTimer.Interval=1000;remoteClipboardTimer.Tick+=(s,e)=>{remoteClipboardTimer.Stop();var current=sharing;if(current!=null)ApplyRemoteClipboard(current,shareGeneration);};observedClipboardSequence=GetClipboardSequenceNumber();clipboardMonitorTimer.Interval=500;clipboardMonitorTimer.Tick+=(s,e)=>ObserveClipboard();clipboardMonitorTimer.Start();RefreshSharing();
 }
 void QueueClipboardRead(){if(closing)return;shareClipboardTimer.Stop();shareClipboardTimer.Start();}
 void RefreshSharing(){var current=sharing;bool dragging=dragDrop!=null&&dragDrop.Busy;sendFile.Enabled=current!=null&&current.CanSendFile&&!dragging;cancelFile.Enabled=dragging||(current!=null&&current.Busy);sharingCapabilities.Text=SharingSummary(current,shareText.Checked,receiveFiles.Checked);if(clipboardReadRequested&&current!=null&&current.CanSendText)QueueClipboardRead();}
 internal static string SharingSummary(SharingSession current,bool text,bool files){
  if(current==null||!current.Connected)return "Aguardando o canal de compartilhamento protegido.";
  if(!current.Negotiated)return "Canal conectado; aguardando as opções do outro PC.";
  return "Texto: "+(!text?"desativado neste PC":!current.PeerTextEnabled?"desativado no outro PC":"ativo nos dois PCs")+". Arquivos: "+(!current.PeerReceiveFilesEnabled?"outro PC não permite receber":"envio disponível")+"; "+(files?"este PC permite receber":"recebimento local desativado")+". Arrastar: "+(current.PeerSupportsDrag?"extensão compatível":"atualize o outro PC para 0.3.6")+".";
 }
 void StartSharing(Connection control,bool server){StopSharing();shareServer=server;shareAddress=control.RemoteAddress;shareFingerprint=control.PeerFingerprint;TrySharing();}
 void StopSharing(){if(dragDrop!=null)dragDrop.Reset();Interlocked.Increment(ref shareGeneration);shareAddress=shareFingerprint=null;clipboardReadRequested=false;remoteClipboardTimer.Stop();Interlocked.Exchange(ref remoteText,null);if(shareListener!=null){shareListener.Stop();shareListener=null;}if(sharePending!=null){try{sharePending.Close();}catch{}sharePending=null;}var current=sharing;sharing=null;if(current!=null)current.Dispose();}
 void TrySharing(){
  if(closing||string.IsNullOrEmpty(shareFingerprint)||sharePending!=null)return;if(sharing!=null){sharing.RefreshOptions();return;}int run=shareGeneration;string pin=shareFingerprint;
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
  current.Changed+=()=>UI(()=>{if(sharing!=current)return;if(current.IsClosed){if(dragDrop!=null)dragDrop.Reset();sharing=null;Interlocked.Exchange(ref remoteText,null);remoteClipboardTimer.Stop();}RefreshSharing();});
  current.Status+=message=>UI(()=>{if(sharing==current){sharingStatus.Text=message;RefreshSharing();}});
  current.TextReceived+=text=>{if(run!=shareGeneration)return;Interlocked.Exchange(ref remoteText,text);ApplyRemoteClipboard(current,run);};
  current.FileOffered+=offer=>UI(()=>{
   if(sharing!=current||!receiveFiles.Checked){current.Reject(offer.Id);return;}if(!current.HasOffer(offer.Id))return;
   if(dragDrop!=null&&dragDrop.ReceiveOffer(current,offer))return;
   if(dragDrop!=null&&dragDrop.Busy){current.Reject(offer.Id);return;}
   Show();WindowState=FormWindowState.Normal;Activate();ShowPage(3);
   using(var dialog=new SaveFileDialog{Title="Salvar arquivo recebido — arquivos existentes serão preservados",FileName=offer.Name,OverwritePrompt=false,InitialDirectory=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),Filter="Todos os arquivos (*.*)|*.*"}){
    if(dialog.ShowDialog(this)!=DialogResult.OK){current.Reject(offer.Id);return;}string destination=dialog.FileName;new Thread(()=>current.Accept(offer.Id,destination)){IsBackground=true}.Start();
   }
  });
  current.FileSaved+=path=>UI(()=>{if(sharing==current){sharingStatus.Text=dragDrop!=null&&dragDrop.Busy?"Arquivo preparado. Continue o arraste para escolher o destino.":"Recebido em: "+path;RefreshSharing();}});
  if(dragDrop!=null)dragDrop.Bind(current);current.Start();
 }
 void SendClipboardText(){
  var current=sharing;if(!clipboardReadRequested||current==null||!current.CanSendText)return;
  if(Interlocked.CompareExchange(ref outboundReading,1,0)!=0){QueueClipboardRead();return;}
  clipboardReadRequested=false;int run=shareGeneration;uint sequence=GetClipboardSequenceNumber();
  var worker=new Thread(()=>{bool retry=false;try{
   string text=null;bool read=ClipboardAccess.Try(()=>{var data=Clipboard.GetDataObject();if(data!=null&&!SharingClipboard.Ignore(data))text=data.GetData(DataFormats.UnicodeText,true) as string;},()=>!closing&&run==shareGeneration&&sharing==current&&current.CanSendText);
   if(!read){retry=true;return;}if(sequence!=GetClipboardSequenceNumber()){retry=true;return;}if(text==null)return;
   if(Encoding.UTF8.GetByteCount(text)>ShareWire.MaxText){UI(()=>sharingStatus.Text="Texto maior que 1 MB não enviado.");return;}
   if(run==shareGeneration&&sharing==current&&current.CanSendText)current.SendText(text);
  }catch(Exception e){UI(()=>sharingStatus.Text="Não foi possível ler o clipboard: "+e.Message);}finally{
   Interlocked.Exchange(ref outboundReading,0);if(retry)UI(()=>{if(run==shareGeneration&&sharing==current&&current.CanSendText){clipboardReadRequested=true;QueueClipboardRead();}});
  }});worker.IsBackground=true;worker.SetApartmentState(ApartmentState.STA);worker.Start();
 }
 void ApplyRemoteClipboard(SharingSession current,int run){
  if(closing||run!=shareGeneration||sharing!=current||!current.CanSendText||Interlocked.CompareExchange(ref remoteWriting,1,0)!=0)return;
  var worker=new Thread(()=>{try{while(!closing&&run==shareGeneration&&sharing==current&&current.CanSendText){string text=Interlocked.Exchange(ref remoteText,null);if(text==null)break;
   if(!ClipboardAccess.Try(()=>Clipboard.SetDataObject(SharingClipboard.Received(text),true,1,0),()=>!closing&&run==shareGeneration&&sharing==current&&current.CanSendText)){
    if(!closing&&run==shareGeneration&&sharing==current&&current.CanSendText)Interlocked.CompareExchange(ref remoteText,text,null);UI(()=>sharingStatus.Text="Clipboard ocupado; o texto recebido será aplicado automaticamente quando liberar.");break;
   }
  }}catch(Exception e){UI(()=>sharingStatus.Text="Falha ao aplicar o texto recebido: "+e.Message);}finally{Interlocked.Exchange(ref remoteWriting,0);UI(()=>{if(!closing&&remoteText!=null&&run==shareGeneration&&sharing==current&&current.CanSendText)remoteClipboardTimer.Start();});}});worker.IsBackground=true;worker.SetApartmentState(ApartmentState.STA);worker.Start();
 }
}
}
