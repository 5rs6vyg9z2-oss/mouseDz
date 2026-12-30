using System;
using System.Drawing;
using System.Windows.Forms;
namespace MouseDz {
static class Theme {
    public static readonly Color Background = Color.FromArgb(16, 20, 22);
    public static readonly Color Sidebar = Color.FromArgb(16, 16, 16);
    public static readonly Color Surface = Color.FromArgb(26, 31, 33);
    public static readonly Color Input = Color.FromArgb(19, 23, 25);
    public static readonly Color Border = Color.FromArgb(52, 63, 65);
    public static readonly Color Text = Color.FromArgb(241, 245, 243);
    public static readonly Color Muted = Color.FromArgb(168, 182, 178);
    public static readonly Color Green = Color.FromArgb(85, 201, 149);
    public static readonly Color Selected = Color.FromArgb(29, 53, 46);
    public static readonly Color Violet = Color.FromArgb(187, 161, 227);
    public static readonly Color Error = Color.FromArgb(255, 153, 153);
}
sealed class ThemedButton:Button {
    protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);if(!Enabled){using(var fill=new SolidBrush(Color.FromArgb(28,35,31)))e.Graphics.FillRectangle(fill,ClientRectangle);using(var border=new Pen(Theme.Border))e.Graphics.DrawRectangle(border,0,0,Width-1,Height-1);TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,Theme.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);}}
}
sealed class SmoothPanel : Panel {
    readonly int cornerRadius;

    public SmoothPanel() : this(0) { }

    public SmoothPanel(int cornerRadius) {
        this.cornerRadius = cornerRadius;
        DoubleBuffered = true;
        ResizeRedraw = true;
    }

    protected override void OnResize(EventArgs e) {
        base.OnResize(e);
        int diameter = Math.Min(cornerRadius * 2 * DeviceDpi / 96, Math.Min(Width, Height));
        if (diameter <= 0) return;
        using (var path = new System.Drawing.Drawing2D.GraphicsPath()) {
            path.AddArc(0, 0, diameter, diameter, 180, 90);
            path.AddArc(Width - diameter, 0, diameter, diameter, 270, 90);
            path.AddArc(Width - diameter, Height - diameter, diameter, diameter, 0, 90);
            path.AddArc(0, Height - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            Region = new Region(path);
        }
    }
}
sealed partial class MainForm {
    readonly Label invitationHint=new Label(),receiverSummary=new Label();
    readonly Label connectedLabel = new Label { AutoSize = true };
    readonly ComboBox connectedComputers = new ComboBox();
    readonly ToolTip tooltips=new ToolTip();
    readonly System.Windows.Forms.Timer validationTimer=new System.Windows.Forms.Timer(),clipboardTimer=new System.Windows.Forms.Timer();
    readonly SmoothPanel[] pages={new SmoothPanel(14),new SmoothPanel(14),new SmoothPanel(14),new SmoothPanel(14)};
    readonly Button[] navigation={new ThemedButton(),new ThemedButton(),new ThemedButton(),new ThemedButton()};
    int clipboardAttempts;
    void BuildInterface(){
        DoubleBuffered=true;
        Text="mouseDz · "+Updater.CurrentVersion;AutoScaleMode=AutoScaleMode.Dpi;KeyPreview=true;
        ClientSize=new Size(900,Math.Max(560,Math.Min(740,Screen.PrimaryScreen.WorkingArea.Height-110)));MinimumSize=new Size(790,630);
        StartPosition=FormStartPosition.CenterScreen;Font=new Font("Segoe UI",10);BackColor=Theme.Background;ForeColor=Theme.Text;Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 218));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.Controls.Add(BuildSidebar(), 0, 0);

        var content = new TableLayoutPanel {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            Margin = Padding.Empty, Padding = new Padding(20), BackColor = Theme.Background
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var body = new SmoothPanel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        foreach (var page in pages) {
            page.Dock = DockStyle.Fill;
            page.BackColor = Theme.Surface;
            page.AutoScroll = true;
            page.Padding = new Padding(20);
            body.Controls.Add(page);
        }
        content.Controls.Add(body, 0, 0);
        BuildControlPage();BuildReceivePage();BuildSettingsPage();BuildSharingPage();
        var footer = new TableLayoutPanel {
            Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1,
            Margin = new Padding(0, 12, 0, 0), Padding = new Padding(16, 10, 16, 10),
            BackColor = Theme.Surface
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.Controls.Add(TextLabel("Conexão", 9, true, Theme.Green));
        status.Text = "Pronto. Cole um convite ou gere um para receber controle.";
        status.Dock = DockStyle.Fill;
        status.AutoSize = true;
        status.MaximumSize = new Size(490, 0);
        status.ForeColor = Theme.Text;
        status.Margin = new Padding(0, 5, 0, 3);
        footer.Controls.Add(status);
        footer.Controls.Add(TextLabel("Ctrl + Alt + F12  ·  voltar ao controle local", 9, false, Theme.Muted));
        content.Controls.Add(footer, 0, 1);
        root.Controls.Add(content, 1, 0);
        Controls.Add(root);
        validationTimer.Interval=180;validationTimer.Tick+=(s,e)=>ValidateInvitation();clipboardTimer.Interval=100;clipboardTimer.Tick+=(s,e)=>{clipboardTimer.Stop();ReadClipboard();};
        ShowPage(preferences.ReceiveMode?1:0);ValidateInvitation();
    }
    TableLayoutPanel BuildSidebar() {
        var sidebar = new TableLayoutPanel {
            Dock = DockStyle.Fill, ColumnCount = 1, Margin = Padding.Empty,
            Padding = new Padding(16, 24, 16, 16), BackColor = Theme.Sidebar
        };
        sidebar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var header = new FlowLayoutPanel {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false, Margin = new Padding(0, 0, 0, 22)
        };
        var artwork = typeof(MainForm).Assembly.GetManifestResourceStream("MouseDz.MouseMascot.gif");
        if (artwork != null) {
            var image = Image.FromStream(artwork);
            var mascot = new PictureBox {
                Image = image, Size = new Size(38, 38), SizeMode = PictureBoxSizeMode.Zoom,
                Margin = new Padding(0, 0, 5, 0), AccessibleName = "Mascote MouseDZ"
            };
            mascot.Disposed += (sender, args) => { image.Dispose(); artwork.Dispose(); };
            header.Controls.Add(mascot);
        }
        var brand = TextLabel("mouseDz", 16, true, Theme.Text);
        brand.Margin = new Padding(1, 6, 0, 0);
        header.Controls.Add(brand);
        sidebar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        sidebar.Controls.Add(header, 0, 0);

        string[] titles = { "Controlar outro PC", "Receber controle", "Preferências", "Compartilhar" };
        for (int i = 0; i < navigation.Length; i++) {
            int index = i;
            var button = navigation[i];
            button.Text = titles[i];
            StyleButton(button, false);
            button.AutoSize = false;
            button.MinimumSize = Size.Empty;
            button.Dock = DockStyle.Fill;
            button.Padding = new Padding(12, 0, 6, 0);
            button.Margin = new Padding(0, 0, 0, 6);
            button.TextAlign = ContentAlignment.MiddleLeft;
            button.Click += (sender, args) => ShowPage(index);
            sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            sidebar.Controls.Add(button, 0, i + 1);
        }

        int spacerRow = navigation.Length + 1;
        sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        sidebar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var version = TextLabel(Updater.CurrentVersion + " · Prévia", 9, false, Theme.Muted);
        version.Margin = new Padding(4, 0, 0, 0);
        sidebar.Controls.Add(version, 0, spacerRow + 1);
        return sidebar;
    }
    Label TextLabel(string text,float size,bool bold,Color color){return new Label{Text=text,AutoSize=true,ForeColor=color,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),Margin=Padding.Empty};}
    void StyleButton(Button button,bool primary){button.AutoSize=true;button.MinimumSize=new Size(110,40);button.FlatStyle=FlatStyle.Flat;button.FlatAppearance.BorderSize=1;button.FlatAppearance.BorderColor=primary?Theme.Green:Theme.Border;button.BackColor=primary?Theme.Green:Theme.Surface;button.ForeColor=primary?Theme.Background:Theme.Text;button.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(143,245,177):Color.FromArgb(39,45,43);button.FlatAppearance.MouseDownBackColor=primary?Color.FromArgb(87,200,128):Color.FromArgb(58,48,79);button.Padding=new Padding(12,6,12,6);button.Cursor=Cursors.Hand;button.Margin=new Padding(0,0,10,8);}
    TableLayoutPanel CardLayout(SmoothPanel page) {
        var card = new TableLayoutPanel {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Margin = Padding.Empty
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.Controls.Add(card);
        card.ClientSizeChanged += (sender, args) => {
            if (card.ClientSize.Width <= 0) return;
            card.SuspendLayout();
            try {
                foreach (Control control in card.Controls) {
                    if (control is Label && control.MaximumSize.Width > 0) {
                        control.MaximumSize = new Size(
                            Math.Max(1, card.ClientSize.Width - control.Margin.Horizontal), 0);
                    }
                }
            } finally { card.ResumeLayout(); }
        };
        return card;
    }
    Label Paragraph(string text){var label=TextLabel(text,10,false,Theme.Muted);label.MaximumSize=new Size(740,0);label.Margin=new Padding(0,8,0,16);return label;}
    FlowLayoutPanel Actions(params Button[] buttons){var row=new FlowLayoutPanel{AutoSize=true,Dock=DockStyle.Fill,Margin=new Padding(0,8,0,0),WrapContents=true};foreach(var button in buttons)row.Controls.Add(button);return row;}
    void BuildControlPage(){
        var p=CardLayout(pages[0]);p.Controls.Add(TextLabel("Conectar a outro PC",19,true,Theme.Text));p.Controls.Add(Paragraph("No outro PC, abra Receber controle e copie o convite. Depois, cole aqui."));
        connectedLabel.ForeColor = Theme.Green;
        connectedLabel.Margin = new Padding(0, 0, 0, 6);
        connectedLabel.Visible = false;
        p.Controls.Add(connectedLabel);
        connectedComputers.DropDownStyle = ComboBoxStyle.DropDownList;
        connectedComputers.FlatStyle = FlatStyle.Flat;
        connectedComputers.AccessibleName = "PC selecionado para controlar";
        connectedComputers.BackColor = Theme.Input;
        connectedComputers.ForeColor = Theme.Text;
        connectedComputers.Width = 230;
        connectedComputers.Margin = new Padding(0, 0, 0, 16);
        connectedComputers.Visible = false;
        connectedComputers.SelectionChangeCommitted += (sender, args) => SelectComputer();
        p.Controls.Add(connectedComputers);
        var label=TextLabel("Convite do outro PC",10,true,Theme.Text);label.Margin=new Padding(0,0,0,8);p.Controls.Add(label);
        var border=new SmoothPanel(8){Height=76,Dock=DockStyle.Fill,Padding=new Padding(12),BackColor=Theme.Input,Margin=Padding.Empty};
        invitation.Multiline=true;invitation.AcceptsReturn=false;invitation.ScrollBars=ScrollBars.Vertical;invitation.BorderStyle=BorderStyle.None;invitation.BackColor=Theme.Input;invitation.ForeColor=Theme.Green;invitation.Font=new Font("Consolas",10);invitation.Dock=DockStyle.Fill;invitation.MaxLength=8192;invitation.ShortcutsEnabled=true;invitation.AccessibleName="Convite do outro computador";invitation.AccessibleDescription="Cole aqui o texto completo, começando com mouseDz://";invitation.Text=preferences.LastInvite??"";invitation.Enter+=(s,e)=>border.Invalidate();invitation.Leave+=(s,e)=>border.Invalidate();border.Controls.Add(invitation);p.Controls.Add(border);
        invitationHint.AutoSize=true;invitationHint.MaximumSize=new Size(740,0);invitationHint.Margin=new Padding(0,8,0,8);p.Controls.Add(invitationHint);
        paste.Text="Colar convite";StyleButton(paste,false);paste.ForeColor=Theme.Violet;paste.FlatAppearance.BorderColor=Theme.Violet;importInvite.Text="Abrir arquivo…";StyleButton(importInvite,false);p.Controls.Add(Actions(paste,importInvite));
        var position=TextLabel("Onde fica a tela do outro PC?",10,true,Theme.Text);position.Margin=new Padding(0,14,0,8);p.Controls.Add(position);
        side.DropDownStyle=ComboBoxStyle.DropDownList;side.Items.AddRange(new object[]{"À direita deste PC","À esquerda deste PC"});side.SelectedIndex=preferences.Edge;side.FlatStyle=FlatStyle.Flat;side.BackColor=Theme.Input;side.ForeColor=Theme.Text;side.Width=230;side.Margin=new Padding(0,8,14,8);
        p.Controls.Add(side);
        connect.Text="Conectar";StyleButton(connect,true);stop.Text="Desconectar";StyleButton(stop,false);p.Controls.Add(Actions(connect,stop));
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
                navigation[i].BackColor=selected?Theme.Selected:Theme.Sidebar;
                navigation[i].FlatAppearance.BorderColor=selected?Theme.Green:Theme.Sidebar;
                navigation[i].FlatAppearance.MouseOverBackColor=selected?Theme.Selected:Theme.Surface;
                navigation[i].FlatAppearance.MouseDownBackColor=Theme.Selected;
            }
            pages[index].BringToFront();
        } finally {body.ResumeLayout();}
    }
}
}
