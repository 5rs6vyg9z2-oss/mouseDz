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
    public static string Extract(string text) {Invite value;return TryParse(text,out value)?value.Encode():(text??"").Trim();}
    public static bool TryParse(string text,out Invite invite) {
        invite=null;text=(text??"").Trim();if(text.Length>8192)return false;
        var clean=new StringBuilder(text.Length);
        foreach(char c in text)if(System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c)!=System.Globalization.UnicodeCategory.Format)clean.Append(char.IsWhiteSpace(c)?' ':c);
        string value;try{value=Uri.UnescapeDataString(clean.ToString());}catch(UriFormatException){return false;}
        foreach(Match match in Regex.Matches(value,@"mouseDz\s*:\s*/\s*/(?<payload>[A-Za-z0-9+/_=-]+(?:[ \t\r\n]+[A-Za-z0-9+/_=-]+)*)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)){
            string[] tokens=Regex.Split(match.Groups["payload"].Value,@"\s+");var candidate=new StringBuilder();
            for(int i=0;i<tokens.Length && i<64;i++){candidate.Append(tokens[i]);if(candidate.Length>4096)break;if(Decode(candidate.ToString(),out invite))return true;}
        }
        return false;
    }
    static bool Decode(string payload,out Invite invite){
        invite=null;
        try{
            payload=payload.Replace('-','+').Replace('_','/');
            if(payload.Length%4==1)return false;
            payload=payload.PadRight((payload.Length+3)/4*4,'=');
            string[] fields=new UTF8Encoding(false,true).GetString(Convert.FromBase64String(payload)).Split('\n');
            if(fields.Length!=3)return false;
            string name=fields[0].Trim(),fingerprint=fields[2].Trim().ToUpperInvariant();
            if(name.Length<1||name.Length>64||!Identity.Valid(fingerprint))return false;
            foreach(char c in name)if(char.IsControl(c))return false;
            string[] addresses=fields[1].Trim().Split(',');if(addresses.Length<1||addresses.Length>16)return false;
            for(int i=0;i<addresses.Length;i++){IPAddress ip;if(!IPAddress.TryParse(addresses[i].Trim(),out ip)||ip.AddressFamily!=AddressFamily.InterNetwork||IPAddress.Any.Equals(ip)||IPAddress.Broadcast.Equals(ip))return false;addresses[i]=ip.ToString();}
            invite=new Invite{Name=name,Addresses=addresses,Fingerprint=fingerprint};return true;
        }catch(FormatException){return false;}catch(DecoderFallbackException){return false;}
    }
    public string[] ConnectionTargets() {
        var targets=new List<string>();
        foreach(string address in Addresses)if(!targets.Contains(address))targets.Add(address);
        if(Uri.CheckHostName(Name)==UriHostNameType.Dns&&!targets.Contains(Name))targets.Add(Name);
        return targets.ToArray();
    }
    public Invite RememberVerified(string address){
        IPAddress parsed;if(!IPAddress.TryParse(address,out parsed)||parsed.AddressFamily!=AddressFamily.InterNetwork||parsed.Equals(IPAddress.Any)||parsed.Equals(IPAddress.Broadcast))return this;
        var addresses=new List<string>{parsed.ToString()};foreach(string known in Addresses)if(!addresses.Contains(known)&&addresses.Count<8)addresses.Add(known);
        return new Invite{Name=Name,Fingerprint=Fingerprint,Addresses=addresses.ToArray()};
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
    public bool AutomaticSetupApplied;
    public bool ShareText,ReceiveFiles;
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
