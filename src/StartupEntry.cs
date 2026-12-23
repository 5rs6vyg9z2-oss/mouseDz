using System;
using System.IO;
using Microsoft.Win32;
using System.Windows.Forms;
namespace MouseDz {
static class StartupEntry {
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ValueName="mouseDz";
    internal static void ApplyAutomaticSetup(Preferences preferences, Action<bool> setStartup, Action save) {
        if(preferences.AutomaticSetupApplied)return;
        setStartup(true);
        bool previous=preferences.AutoReconnect;
        preferences.AutoReconnect=true;preferences.AutomaticSetupApplied=true;
        try {save();}catch {preferences.AutoReconnect=previous;preferences.AutomaticSetupApplied=false;throw;}
    }
    public static string Command(string path){return "\""+Path.GetFullPath(path)+"\" --startup";}
    public static bool Enabled {
        get {using(var key=Registry.CurrentUser.OpenSubKey(RunKey))return key!=null && string.Equals(key.GetValue(ValueName) as string,Command(Application.ExecutablePath),StringComparison.OrdinalIgnoreCase);}
    }
    public static void Set(bool enabled){
        using(var key=Registry.CurrentUser.CreateSubKey(RunKey)) {
            if(key==null)throw new IOException("Não foi possível acessar a inicialização deste usuário.");
            if(enabled)key.SetValue(ValueName,Command(Application.ExecutablePath),RegistryValueKind.String);
            else key.DeleteValue(ValueName,false);
        }
        if(Enabled!=enabled)throw new IOException("O Windows não confirmou a configuração de inicialização.");
    }
}
}
