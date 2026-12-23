using System;
using System.Collections.Specialized;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
namespace MouseDz {
// OLE objects stay local. Only a verified staged file and a bounded gesture cross TLS.
sealed class DragCoordinator:IDisposable {
 readonly Form owner;readonly InputBridge bridge;readonly Func<SharingSession> session;readonly Func<bool> allowed;readonly Action<string> status;
 readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();readonly DragEdgeWindow edge;
 sealed class Source {public string Id;public int Edge,Y;public bool WasReceiving,Committed,LocalEnded,Accepted,Running;public DateTime Began=DateTime.UtcNow,CommittedAt,CompatibilityDeadline=DateTime.MaxValue;}
 sealed class Target {public string Id,Path;public DragStart Start;public bool Accepted,Active,Canceled;public DateTime Began=DateTime.UtcNow;}
 Source source;Target target;bool disposed;
 public event Action Changed;
 void Change(){if(Changed!=null)Changed();}
 public bool Busy{get{return source!=null||target!=null;}}
 public DragCoordinator(Form owner,InputBridge bridge,Func<SharingSession> session,Func<bool> allowed,Action<string> status){
  this.owner=owner;this.bridge=bridge;this.session=session;this.allowed=allowed;this.status=status;
  edge=new DragEdgeWindow();edge.DragEnter+=Enter;edge.DragOver+=Over;edge.DragLeave+=(s,e)=>{if(source!=null&&!source.Committed)CancelSource("Preparação cancelada; o original foi preservado.");};edge.DragDrop+=Drop;
  timer.Interval=20;timer.Tick+=(s,e)=>Tick();timer.Start();
 }
 void Post(Action action){if(disposed||owner.IsDisposed)return;try{owner.BeginInvoke(new Action(()=>{if(!disposed)action();}));}catch(InvalidOperationException){}}
 public void Bind(SharingSession current){
  current.FileSent+=id=>Post(()=>{if(session()==current&&source!=null&&source.Id==id)source.CompatibilityDeadline=DateTime.UtcNow.AddSeconds(5);});
  current.DragReady+=id=>Post(()=>{if(session()!=current||source==null||source.Id!=id)return;if((Native.GetAsyncKeyState(1)&0x8000)==0){CancelSource("Mantenha o botão pressionado até o cursor atravessar.");return;}source.Committed=true;source.CommittedAt=DateTime.UtcNow;edge.Caption="Abrindo no outro PC…";Native.Button(1,false);});
  current.DragAccepted+=id=>Post(()=>{if(session()!=current||source==null||source.Id!=id||!source.LocalEnded)return;source.Accepted=true;if(!source.WasReceiving&&!bridge.BeginFileDrag(source.Edge,source.Y))CancelSource("Arraste cancelado antes da passagem.");});
  current.DragRunning+=id=>Post(()=>{if(session()!=current||source==null||source.Id!=id)return;source.Running=true;bridge.FileDragRunning();});
  current.DragRequested+=start=>Post(()=>Request(current,start));
  current.DragFinished+=result=>Post(()=>{if(session()!=current||source==null||source.Id!=result.Id)return;bool localInput=source.WasReceiving;source=null;bridge.BoundaryBlocked=false;bridge.FileDragRunning();if(!result.Copied&&!localInput)bridge.ReturnLocal();Change();status(result.Copied?"Arquivo copiado no local escolhido. Original preservado.":"Arraste cancelado. Original preservado.");});
  current.TransferCanceled+=id=>Post(()=>{if(session()!=current)return;if(source!=null&&source.Id==id)CancelSource("Arraste cancelado pelo outro PC.",false);if(target!=null&&target.Id==id)CancelTarget(false);});
  current.FileReceived+=(offer,path)=>{if(offer.Drag)Post(()=>{if(session()!=current||target==null||target.Id!=offer.Id){DiscardLater(path);return;}target.Path=path;target.Began=DateTime.UtcNow;current.MarkDragReady(offer.Id);status("Arquivo preparado. Aguardando o arraste do outro PC.");});};
 }
 public bool ReceiveOffer(SharingSession current,FileOffer offer){
  if(!offer.Drag)return false;
  if(disposed||session()!=current||!allowed()||target!=null||source!=null){current.Reject(offer.Id);return true;}
  var waiting=new Target{Id=offer.Id};target=waiting;Change();
  new Thread(()=>{string path=null;try{path=DragStorage.Reserve(offer);Post(()=>{if(target==waiting)waiting.Path=path;});if(disposed||session()!=current||!current.Accept(offer.Id,path)){DiscardLater(path);Post(()=>{if(target==waiting)target=null;});}}
   catch(Exception e){current.Reject(offer.Id);DiscardLater(path);Post(()=>{if(target==waiting)target=null;status("Não foi possível preparar o arraste: "+e.Message);});}}){IsBackground=true,Priority=ThreadPriority.BelowNormal}.Start();
  return true;
 }
 internal static string Selection(IDataObject data){
  if(data==null||!data.GetDataPresent(DataFormats.FileDrop,false))return null;
  var paths=data.GetData(DataFormats.FileDrop,false) as string[];
  if(paths==null||paths.Length!=1||string.IsNullOrWhiteSpace(paths[0]))return null;
  string path=paths[0];if(!Path.IsPathRooted(path)||path.StartsWith(@"\\",StringComparison.Ordinal)||!ShareWire.SafeName(Path.GetFileName(path)))return null;
  return path;
 }
 void Enter(object sender,DragEventArgs e){
  e.Effect=DragDropEffects.None;var current=session();string path;
  try{path=Selection(e.Data);}catch(Exception){return;}
  if(path==null||current==null||!current.CanSendDrag||source!=null||target!=null||(!bridge.Ready&&!bridge.IsReceiving)){edge.Caption="Um arquivo local por vez";return;}
  var drag=new Source{Edge=bridge.DepartureEdge,Y=NormalizedY(e.Y),WasReceiving=bridge.IsReceiving};
  bridge.BoundaryBlocked=true;drag.Id=current.SendDragFile(path);if(drag.Id==null){bridge.BoundaryBlocked=false;return;}source=drag;Change();
  e.Effect=DragDropEffects.Copy;edge.Caption="Preparando… mantenha pressionado";status("Preparando o arquivo no outro PC. Mantenha o botão pressionado; saia da faixa para cancelar.");
 }
 void Over(object sender,DragEventArgs e){e.Effect=source!=null?DragDropEffects.Copy:DragDropEffects.None;if(source!=null)source.Y=NormalizedY(e.Y);}
 static int NormalizedY(int y){var all=SystemInformation.VirtualScreen;return Math.Max(0,Math.Min(10000,(int)((long)(y-all.Top)*10000/Math.Max(1,all.Height-1))));}
 void Drop(object sender,DragEventArgs e){
  e.Effect=DragDropEffects.None;var drag=source;
  if(drag==null||!drag.Committed){CancelSource("Mantenha pressionado até o cursor atravessar; soltar antes cancela o envio.");return;}
  e.Effect=DragDropEffects.Copy;drag.LocalEnded=true;drag.Began=DateTime.UtcNow;edge.Hide();
  Post(()=>{if(source!=drag)return;var current=session();if(current==null){CancelSource("Conexão encerrada.");return;}if(drag.WasReceiving)bridge.ReturnLocal();if(!current.StartDrag(new DragStart{Id=drag.Id,Edge=drag.Edge,Y=drag.Y,LocalInput=drag.WasReceiving}))CancelSource("Não foi possível iniciar o arraste.");});
 }
 void Request(SharingSession current,DragStart start){
  if(session()!=current||!allowed()||target==null||target.Id!=start.Id||target.Start!=null||string.IsNullOrEmpty(target.Path)||!File.Exists(target.Path)) {current.CancelDrag(start.Id);return;}
  // LocalInput is valid only when this PC was controlling the peer or has just returned.
  if(start.LocalInput&&!bridge.Ready){current.CancelDrag(start.Id);CancelTarget(false);return;}
  if(!start.LocalInput&&bridge.Ready){current.CancelDrag(start.Id);CancelTarget(false);return;}
  target.Start=start;target.Began=DateTime.UtcNow;bridge.BoundaryBlocked=true;
 }
 void Tick(){
  if(disposed)return;var current=session();bridge.FileDropAvailable=current!=null&&current.CanSendDrag;
  if(current==null||current.IsClosed){Reset();return;}
  if(source!=null){if(source.Committed&&!source.LocalEnded&&DateTime.UtcNow-source.CommittedAt>TimeSpan.FromSeconds(3))CancelSource("Não foi possível concluir o arraste local. Original preservado.");else if(!source.Committed&&DateTime.UtcNow>source.CompatibilityDeadline)CancelSource("Atualize os dois PCs para usar arrastar entre telas.");else if(DateTime.UtcNow-source.Began>TimeSpan.FromMinutes(15))CancelSource("Tempo de preparação esgotado.");else if(source.LocalEnded&&!source.Running&&DateTime.UtcNow-source.Began>TimeSpan.FromSeconds(20))CancelSource("O outro PC não iniciou o arraste. Atualize os dois PCs.");return;}
  if(target!=null){
   if(!allowed()){CancelTarget(true);return;}
   var task=target;if(task.Active)return;
   if(DateTime.UtcNow-task.Began>TimeSpan.FromMinutes(15)){CancelTarget(true);return;}
   if(task.Start==null)return;
   if(bridge.IsSending)return;
   if(!task.Accepted){task.Accepted=true;current.AcceptDrag(task.Id);}
   if(task.Start.LocalInput||bridge.IsReceiving){StartNative(current,task);return;}
   if(DateTime.UtcNow-task.Began>TimeSpan.FromSeconds(5))CancelTarget(true);
   return;
  }
  bool button=(Native.GetAsyncKeyState(1)&0x8000)!=0;
  if(!button||!bridge.FileDropAvailable||(!bridge.IsReceiving&&(!bridge.Ready||bridge.IsSending))){edge.Hide();return;}
  var mouse=Cursor.Position;var all=SystemInformation.VirtualScreen;int side=bridge.DepartureEdge;
  if((side==0&&mouse.X<all.Right-64)||(side==1&&mouse.X>all.Left+63)){edge.Hide();return;}
  Rectangle screen=Screen.FromPoint(mouse).Bounds;int x=side==0?all.Right-24:all.Left;
  edge.Bounds=new Rectangle(x,screen.Top,24,screen.Height);edge.Caption="Arraste para o outro PC";
  if(!edge.Visible)edge.Show();
 }
 void StartNative(SharingSession current,Target task){
  if(task.Start.LocalInput&&!bridge.PhysicalLeftDown){CancelTarget(true);return;}
  task.Active=true;edge.Hide();bridge.BoundaryBlocked=true;
  QueryContinueDragEventHandler query=(s,e)=>{bool invalid=disposed||task.Canceled||session()!=current||current.IsClosed||(!task.Start.LocalInput&&!bridge.IsReceiving);e.Action=NativeAction(invalid,e.EscapePressed,task.Start.LocalInput?bridge.PhysicalLeftDown:bridge.DragButtonHeld);};
  owner.QueryContinueDrag+=query;
  try{
   if(task.Start.LocalInput){Rectangle all=SystemInformation.VirtualScreen;int x=task.Start.Edge==0?all.Left+12:all.Right-13;int y=all.Top+(int)((long)task.Start.Y*(all.Height-1)/10000);Rectangle monitor=Screen.FromPoint(new Point(x,y)).Bounds;Native.SetCursorPos(Math.Max(monitor.Left,Math.Min(monitor.Right-1,x)),Math.Max(monitor.Top,Math.Min(monitor.Bottom-1,y)));}
   var data=new DataObject();var files=new StringCollection();files.Add(task.Path);data.SetFileDropList(files);
   bridge.DragButton(true);current.RunDrag(task.Id);
   DragDropEffects effect=owner.DoDragDrop(data,DragDropEffects.Copy);
   bool copied=(effect&DragDropEffects.Copy)!=0&&!task.Canceled;current.FinishDrag(task.Id,copied);
   status(copied?"Arquivo copiado no destino. Original preservado.":"Arraste cancelado. Nenhum original foi removido.");
   if(!copied)DiscardLater(task.Path);
  }catch(Exception e){current.FinishDrag(task.Id,false);DiscardLater(task.Path);status("Não foi possível concluir o arraste: "+e.Message);}
  finally{owner.QueryContinueDrag-=query;try{bridge.DragButton(false);}catch(InvalidOperationException){}bridge.BoundaryBlocked=false;if(target==task)target=null;Change();}
 }
 internal static DragAction NativeAction(bool invalid,bool escape,bool held){return invalid||escape?DragAction.Cancel:held?DragAction.Continue:DragAction.Drop;}
 void CancelSource(string message,bool notify=true){var task=source;if(task==null)return;source=null;edge.Hide();bridge.BoundaryBlocked=false;var current=session();if(notify&&current!=null)current.CancelDrag(task.Id);if(task.LocalEnded&&!task.WasReceiving)bridge.ReturnLocal();if(!task.LocalEnded)bridge.BlockBoundaryUntilRelease();Change();status(message);}
 void CancelTarget(bool notify){var task=target;if(task==null)return;task.Canceled=true;if(notify&&session()!=null)session().CancelDrag(task.Id);if(task.Active){try{bridge.DragButton(false);}catch(InvalidOperationException){}}else{DiscardLater(task.Path);target=null;bridge.BoundaryBlocked=false;}Change();}
 public void Cancel(){CancelSource("Arraste cancelado. Original preservado.");CancelTarget(true);}
 static void DiscardLater(string path){if(string.IsNullOrEmpty(path))return;new Thread(()=>DragStorage.Discard(path)){IsBackground=true,Priority=ThreadPriority.BelowNormal}.Start();}
 public void Reset(){if(disposed)return;CancelSource("Arraste interrompido pela desconexão.");CancelTarget(false);edge.Hide();bridge.FileDropAvailable=false;if(target==null)bridge.BoundaryBlocked=false;}
 public void Dispose(){if(disposed)return;Reset();disposed=true;timer.Dispose();edge.Dispose();}
}
sealed class DragEdgeWindow:Form {
 string caption="Arraste para o outro PC";
 public string Caption{set{if(caption==value)return;caption=value;Invalidate();}}
 public DragEdgeWindow(){AllowDrop=true;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;BackColor=Theme.Green;Cursor=Cursors.Hand;}
 protected override bool ShowWithoutActivation{get{return true;}}
 protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x08000080;return p;}}
 protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);e.Graphics.TranslateTransform(Width/2f,Height/2f);e.Graphics.RotateTransform(-90);using(var brush=new SolidBrush(Theme.Background))using(var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter})e.Graphics.DrawString(caption,Font,brush,new RectangleF(-Height/2f,-Width/2f,Height,Width),format);}
}
}
