using System;
using System.IO;
using System.Windows.Forms;
namespace MouseDz {
sealed class InvitationTextBox:TextBox {
    public event Action PasteRequested;
    protected override void WndProc(ref Message message){if(message.Msg==0x302 && PasteRequested!=null){PasteRequested();return;}base.WndProc(ref message);}
}
static class InvitationClipboard {
    public static string Read(IDataObject data){
        if(data==null)return "";
        var files=data.GetData(DataFormats.FileDrop,false) as string[];
        if(files!=null){if(files.Length!=1)throw new IOException("Copie apenas um arquivo de convite por vez.");string extension=Path.GetExtension(files[0]);if(!string.Equals(extension,".mouseDz",StringComparison.OrdinalIgnoreCase) && !string.Equals(extension,".txt",StringComparison.OrdinalIgnoreCase))throw new IOException("Copie um arquivo .mouseDz ou o texto do convite.");if(new FileInfo(files[0]).Length>8192)throw new IOException("O arquivo é maior que um convite. Abra o arquivo correto.");return File.ReadAllText(files[0]);}
        foreach(string format in new[]{DataFormats.UnicodeText,DataFormats.Text,DataFormats.StringFormat}){var text=data.GetData(format,true) as string;if(!string.IsNullOrWhiteSpace(text))return text;}
        var html=data.GetData(DataFormats.Html,true) as string;
        return html??"";
    }
}
}
