using System;
using System.Drawing;
using System.Windows.Forms;
namespace MouseDz {
static class Theme {
    public static readonly Color Background=Color.FromArgb(8,12,11),Surface=Color.FromArgb(17,24,22),Input=Color.FromArgb(10,16,14),Border=Color.FromArgb(43,58,51),Text=Color.FromArgb(240,246,242),Muted=Color.FromArgb(164,181,171),Green=Color.FromArgb(113,231,154),Violet=Color.FromArgb(177,151,255),Error=Color.FromArgb(255,153,153);
}
sealed class ThemedButton:Button {
    protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);if(!Enabled){using(var fill=new SolidBrush(Color.FromArgb(28,35,31)))e.Graphics.FillRectangle(fill,ClientRectangle);using(var border=new Pen(Theme.Border))e.Graphics.DrawRectangle(border,0,0,Width-1,Height-1);TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,Theme.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);}}
}
sealed class SmoothPanel:Panel {public SmoothPanel(){DoubleBuffered=true;ResizeRedraw=true;}}
sealed partial class MainForm {
    readonly Label invitationHint=new Label(),receiverSummary=new Label();
    readonly ToolTip tooltips=new ToolTip();
    readonly System.Windows.Forms.Timer validationTimer=new System.Windows.Forms.Timer(),clipboardTimer=new System.Windows.Forms.Timer();
    readonly SmoothPanel[] pages={new SmoothPanel(),new SmoothPanel(),new SmoothPanel(),new SmoothPanel()};
    readonly Button[] navigation={new ThemedButton(),new ThemedButton(),new ThemedButton(),new ThemedButton()};
    int clipboardAttempts;
    void BuildInterface(){
        DoubleBuffered=true;
        Text="mouseDz · "+Updater.CurrentVersion;AutoScaleMode=AutoScaleMode.Dpi;KeyPreview=true;
        ClientSize=new Size(900,Math.Max(560,Math.Min(740,Screen.PrimaryScreen.WorkingArea.Height-110)));MinimumSize=new Size(790,630);
        StartPosition=FormStartPosition.CenterScreen;Font=new Font("Segoe UI",10);BackColor=Theme.Background;ForeColor=Theme.Text;Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        var root=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(24,16,24,16),BackColor=Theme.Background};
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));root.RowStyles.Add(new RowStyle(SizeType.Absolute,78));root.RowStyles.Add(new RowStyle(SizeType.Absolute,54));root.RowStyles.Add(new RowStyle(SizeType.Percent,100));root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var header=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,110));
        var brand=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Margin=Padding.Empty};brand.Controls.Add(TextLabel("mouseDz",25,true,Theme.Text));brand.Controls.Add(TextLabel("Um mouse. Seus computadores.",10,false,Theme.Muted));header.Controls.Add(brand);
        var version=TextLabel(Updater.CurrentVersion+"  /  PRÉVIA",9,true,Theme.Violet);version.Anchor=AnchorStyles.Right|AnchorStyles.Top;version.Margin=new Padding(0,13,0,0);header.Controls.Add(version);root.Controls.Add(header,0,0);
        var nav=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=4,RowCount=1,Margin=new Padding(0,0,0,8)};
        nav.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        string[] titles={"Controlar outro PC","Receber controle","Preferências","Compartilhar"};
        for(int i=0;i<4;i++){int index=i;nav.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));navigation[i].Text=titles[i];StyleButton(navigation[i],false);navigation[i].AutoSize=false;navigation[i].MinimumSize=Size.Empty;navigation[i].Padding=Padding.Empty;navigation[i].Margin=new Padding(0,0,8,0);navigation[i].Dock=DockStyle.Fill;navigation[i].Click+=(s,e)=>ShowPage(index);nav.Controls.Add(navigation[i],i,0);}root.Controls.Add(nav,0,1);
        var body=new SmoothPanel{Dock=DockStyle.Fill,Margin=Padding.Empty,BackColor=Theme.Background};for(int i=0;i<pages.Length;i++){pages[i].Dock=DockStyle.Fill;pages[i].BackColor=Theme.Surface;pages[i].AutoScroll=true;pages[i].Padding=new Padding(20);body.Controls.Add(pages[i]);}root.Controls.Add(body,0,2);
        BuildControlPage();BuildReceivePage();BuildSettingsPage();BuildSharingPage();
        var footer=new TableLayoutPanel{Dock=DockStyle.Fill,AutoSize=true,ColumnCount=1,Margin=new Padding(0,14,0,0),Padding=new Padding(14,10,14,10),BackColor=Theme.Surface};footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));footer.Controls.Add(TextLabel("CONEXÃO",8,true,Theme.Green));status.Text="Pronto. Cole um convite ou gere um para receber controle.";status.Dock=DockStyle.Fill;status.AutoSize=true;status.MaximumSize=new Size(780,0);status.ForeColor=Theme.Text;status.Margin=new Padding(0,5,0,3);footer.Controls.Add(status);footer.Controls.Add(TextLabel("Ctrl + Alt + F12  ·  voltar ao controle local",9,false,Theme.Muted));root.Controls.Add(footer,0,3);Controls.Add(root);
        validationTimer.Interval=180;validationTimer.Tick+=(s,e)=>ValidateInvitation();clipboardTimer.Interval=100;clipboardTimer.Tick+=(s,e)=>{clipboardTimer.Stop();ReadClipboard();};
        ShowPage(preferences.ReceiveMode?1:0);ValidateInvitation();
    }
    Label TextLabel(string text,float size,bool bold,Color color){return new Label{Text=text,AutoSize=true,ForeColor=color,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),Margin=Padding.Empty};}
    void StyleButton(Button button,bool primary){button.AutoSize=true;button.MinimumSize=new Size(110,40);button.FlatStyle=FlatStyle.Flat;button.FlatAppearance.BorderSize=1;button.FlatAppearance.BorderColor=primary?Theme.Green:Theme.Border;button.BackColor=primary?Theme.Green:Theme.Surface;button.ForeColor=primary?Theme.Background:Theme.Text;button.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(143,245,177):Color.FromArgb(39,45,43);button.FlatAppearance.MouseDownBackColor=primary?Color.FromArgb(87,200,128):Color.FromArgb(58,48,79);button.Padding=new Padding(12,6,12,6);button.Cursor=Cursors.Hand;button.Margin=new Padding(0,0,10,8);}
    TableLayoutPanel CardLayout(SmoothPanel page){var p=new TableLayoutPanel{Dock=DockStyle.Top,AutoSize=true,ColumnCount=1,Margin=Padding.Empty};p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));page.Controls.Add(p);return p;}
    Label Paragraph(string text){var label=TextLabel(text,10,false,Theme.Muted);label.MaximumSize=new Size(740,0);label.Margin=new Padding(0,8,0,16);return label;}
    FlowLayoutPanel Actions(params Button[] buttons){var row=new FlowLayoutPanel{AutoSize=true,Dock=DockStyle.Fill,Margin=new Padding(0,8,0,0),WrapContents=true};foreach(var button in buttons)row.Controls.Add(button);return row;}
    void BuildControlPage(){
        var p=CardLayout(pages[0]);p.Controls.Add(TextLabel("Controle outro computador",19,true,Theme.Text));p.Controls.Add(Paragraph("Use o convite gerado no outro PC. Você pode colar o texto ou abrir o arquivo .mouseDz."));
        var label=TextLabel("CONVITE DO OUTRO COMPUTADOR",9,true,Theme.Violet);label.Margin=new Padding(0,0,0,8);p.Controls.Add(label);
        var border=new SmoothPanel{Height=112,Dock=DockStyle.Fill,Padding=new Padding(12),BackColor=Theme.Input,Margin=Padding.Empty};border.Paint+=(s,e)=>{using(var pen=new Pen(invitation.ContainsFocus?Theme.Green:Theme.Border))e.Graphics.DrawRectangle(pen,0,0,border.Width-1,border.Height-1);};
        invitation.Multiline=true;invitation.AcceptsReturn=false;invitation.ScrollBars=ScrollBars.Vertical;invitation.BorderStyle=BorderStyle.None;invitation.BackColor=Theme.Input;invitation.ForeColor=Theme.Green;invitation.Font=new Font("Consolas",10);invitation.Dock=DockStyle.Fill;invitation.MaxLength=8192;invitation.ShortcutsEnabled=true;invitation.AccessibleName="Convite do outro computador";invitation.AccessibleDescription="Cole aqui o texto completo, começando com mouseDz://";invitation.Text=preferences.LastInvite??"";invitation.Enter+=(s,e)=>border.Invalidate();invitation.Leave+=(s,e)=>border.Invalidate();border.Controls.Add(invitation);p.Controls.Add(border);
        invitationHint.AutoSize=true;invitationHint.MaximumSize=new Size(740,0);invitationHint.Margin=new Padding(0,8,0,8);p.Controls.Add(invitationHint);
        paste.Text="Colar convite";StyleButton(paste,false);paste.ForeColor=Theme.Violet;paste.FlatAppearance.BorderColor=Theme.Violet;importInvite.Text="Abrir arquivo…";StyleButton(importInvite,false);p.Controls.Add(Actions(paste,importInvite));
        var position=TextLabel("POSIÇÃO DO OUTRO PC",9,true,Theme.Muted);position.Margin=new Padding(0,14,0,8);p.Controls.Add(position);
        side.DropDownStyle=ComboBoxStyle.DropDownList;side.Items.AddRange(new object[]{"À direita deste PC","À esquerda deste PC"});side.SelectedIndex=preferences.Edge;side.FlatStyle=FlatStyle.Flat;side.BackColor=Theme.Input;side.ForeColor=Theme.Text;side.Width=230;side.Margin=new Padding(0,8,14,8);
        connect.Text="Conectar";StyleButton(connect,true);stop.Text="Desconectar";StyleButton(stop,false);var row=Actions(connect,stop);row.Controls.Add(side);p.Controls.Add(row);
        p.Controls.Add(Paragraph("Copiar em um PC não transfere o texto ao outro. Envie o convite por mensagem ou use um arquivo."));
        tooltips.SetToolTip(paste,"Cola texto, um convite em mensagem ou um arquivo .mouseDz copiado do Explorador.");
    }
    void BuildReceivePage(){
        var p=CardLayout(pages[1]);p.Controls.Add(TextLabel("Receba controle neste PC",19,true,Theme.Text));p.Controls.Add(Paragraph("Gere um convite e envie para o computador que tem o mouse e o teclado que você quer usar."));
        listen.Text="Gerar convite e receber";StyleButton(listen,true);p.Controls.Add(Actions(listen));
        receiverSummary.AutoSize=true;receiverSummary.ForeColor=Theme.Green;receiverSummary.MaximumSize=new Size(740,0);receiverSummary.Text="Gere um convite neste computador para começar.";receiverSummary.Margin=new Padding(0,16,0,16);p.Controls.Add(receiverSummary);
        copy.Text="Copiar convite";StyleButton(copy,false);copy.ForeColor=Theme.Violet;copy.FlatAppearance.BorderColor=Theme.Violet;saveInvite.Text="Salvar arquivo…";StyleButton(saveInvite,false);copy.Enabled=saveInvite.Enabled=false;p.Controls.Add(Actions(copy,saveInvite));localInvite.ReadOnly=true;localInvite.Visible=false;
        p.Controls.Add(Paragraph("No outro PC, abra Controlar outro PC e use Colar convite ou Abrir arquivo. O primeiro acesso precisará da sua autorização aqui."));
    }
    void BuildSettingsPage(){
        var p=CardLayout(pages[2]);p.Controls.Add(TextLabel("Do seu jeito",19,true,Theme.Text));p.Controls.Add(Paragraph("Mantenha o mouseDz pronto para usar quando entrar no Windows."));
        automatic.Text="Reconectar e procurar automaticamente o PC salvo na rede";automatic.AutoSize=true;automatic.Checked=preferences.AutoReconnect;automatic.ForeColor=Theme.Text;automatic.Margin=new Padding(0,8,0,12);p.Controls.Add(automatic);
        startup.Text="Iniciar com o Windows";startup.AutoSize=true;startup.ForeColor=Theme.Text;startup.Margin=new Padding(0,4,0,12);try{startup.Checked=StartupEntry.Enabled;}catch{}p.Controls.Add(startup);
        startup.Click+=(s,e)=>{try{StartupEntry.Set(startup.Checked);if(startup.Checked)automatic.Checked=true;SetStatus(startup.Checked?"Inicialização com o Windows e reconexão ativadas.":"Inicialização com o Windows desativada.");}catch(Exception error){try{startup.Checked=StartupEntry.Enabled;}catch{startup.Checked=false;}MessageBox.Show(this,error.Message,"Não foi possível alterar a inicialização");}};
        p.Controls.Add(Paragraph("A conexão é retomada após entrar na conta e a rede ficar disponível. O pareamento inicial continua sendo necessário."));
        var checkUpdate=new ThemedButton{Text="Buscar atualizações"};StyleButton(checkUpdate,false);checkUpdate.Click+=(s,e)=>CheckUpdates();p.Controls.Add(Actions(checkUpdate));updateStatus.AutoSize=true;updateStatus.MaximumSize=new Size(740,0);updateStatus.ForeColor=Theme.Muted;updateStatus.Margin=new Padding(0,4,0,18);p.Controls.Add(updateStatus);
        var forget=new ThemedButton{Text="Esquecer computadores autorizados"};StyleButton(forget,false);forget.ForeColor=Theme.Violet;p.Controls.Add(Actions(forget));forget.Click+=(s,e)=>{if(MessageBox.Show(this,"Desconectar e remover os computadores lembrados? Novos acessos precisarão de autorização.","mouseDz",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes){Stop();preferences.TrustedFingerprints.Clear();preferences.LastInvite="";invitation.Clear();automatic.Checked=false;SavePreferences();SetStatus("Autorizações removidas.");}};
    }
    void ShowPage(int index){
        if(index!=0){clipboardGeneration++;clipboardTimer.Stop();}
        var body=pages[index].Parent;
        body.SuspendLayout();
        try {
            for(int i=0;i<pages.Length;i++){
                bool selected=i==index;
                pages[i].Visible=selected;
                navigation[i].ForeColor=selected?Theme.Green:Theme.Muted;
                navigation[i].BackColor=selected?Theme.Surface:Theme.Background;
                navigation[i].FlatAppearance.BorderColor=selected?Theme.Green:Theme.Border;
            }
            pages[index].BringToFront();
        } finally {body.ResumeLayout();}
    }
}
}
