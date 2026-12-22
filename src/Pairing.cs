using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Serialization;

namespace MouseDz {
sealed class Invite {
    public const string Prefix="mouseDz://";
    public string Name, Fingerprint;
    public string[] Addresses;
    public string Encode() {
        return Prefix+Convert.ToBase64String(Encoding.UTF8.GetBytes(Name+"\n"+string.Join(",",Addresses)+"\n"+Fingerprint));
    }
    public static string Extract(string text) {
        text=(text??"").Trim();if(text.Length>8192)return "";
        text=text.Replace("\u200B","").Replace("\uFEFF","");
        var match=Regex.Match(text,@"mouseDz://[A-Za-z0-9+/=]+",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        return match.Success?match.Value:text;
    }
    public static bool TryParse(string text,out Invite invite) {
        invite=null;text=Extract(text);
        if(text.Length>4096 || !text.StartsWith(Prefix,StringComparison.OrdinalIgnoreCase))return false;
        try {
            string[] fields=Encoding.UTF8.GetString(Convert.FromBase64String(text.Substring(Prefix.Length))).Split('\n');
            if(fields.Length!=3 || fields[0].Length<1 || fields[0].Length>64 || !Identity.Valid(fields[2]))return false;
            string[] addresses=fields[1].Split(',');if(addresses.Length<1 || addresses.Length>16)return false;
            foreach(string host in addresses) { IPAddress ip;if(!IPAddress.TryParse(host,out ip) || ip.AddressFamily!=AddressFamily.InterNetwork || IPAddress.Any.Equals(ip) || IPAddress.Broadcast.Equals(ip))return false; }
            invite=new Invite{Name=fields[0],Addresses=addresses,Fingerprint=fields[2]};return true;
        } catch(FormatException){return false;}
    }
    public string[] ConnectionTargets() {
        var targets=new List<string>();
        if(Uri.CheckHostName(Name)==UriHostNameType.Dns)targets.Add(Name);
        foreach(string address in Addresses)if(!targets.Contains(address))targets.Add(address);
        return targets.ToArray();
    }
    public static string[] LocalAddresses() {
        var addresses=new List<string>();
        foreach(var adapter in NetworkInterface.GetAllNetworkInterfaces()) {
            if(adapter.OperationalStatus!=OperationalStatus.Up || adapter.NetworkInterfaceType==NetworkInterfaceType.Loopback)continue;
            foreach(var item in adapter.GetIPProperties().UnicastAddresses)
                if(item.Address.AddressFamily==AddressFamily.InterNetwork && !addresses.Contains(item.Address.ToString()))addresses.Add(item.Address.ToString());
        }
        return addresses.ToArray();
    }
}
public class Preferences {
    public string LastInvite="";
    public bool ReceiveMode;
    public bool AutoReconnect;
    public int Edge;
    public List<string> TrustedFingerprints=new List<string>();
    static string PathName {get{return Path.Combine(Identity.Folder,"preferences.xml");}}
    public static Preferences Load() {
        try {
            if(!File.Exists(PathName) || new FileInfo(PathName).Length>65536)return new Preferences();
            using(var reader=XmlReader.Create(PathName,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null})) {
                var p=(Preferences)new XmlSerializer(typeof(Preferences)).Deserialize(reader);
                if(p.TrustedFingerprints==null)p.TrustedFingerprints=new List<string>();
                p.TrustedFingerprints.RemoveAll(x=>!Identity.Valid(x??""));
                if(p.TrustedFingerprints.Count>32)p.TrustedFingerprints.RemoveRange(32,p.TrustedFingerprints.Count-32);
                p.Edge=p.Edge==1?1:0;return p;
            }
        } catch(IOException){}catch(InvalidOperationException){}catch(XmlException){}catch(UnauthorizedAccessException){}
        return new Preferences();
    }
    public void Save() {
        Directory.CreateDirectory(Identity.Folder);
        string temp=PathName+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            using(var writer=XmlWriter.Create(temp,new XmlWriterSettings{Encoding=new UTF8Encoding(false),Indent=true}))new XmlSerializer(typeof(Preferences)).Serialize(writer,this);
            if(File.Exists(PathName))File.Replace(temp,PathName,null);else File.Move(temp,PathName);
        } finally {if(File.Exists(temp))File.Delete(temp);}
    }
}
}
