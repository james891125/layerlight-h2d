using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LayerLight
{
    internal sealed class Preferences
    {
        public string Host {get;set;} public string Serial {get;set;} public string ProtectedCode {get;set;}
        public bool AutoLive {get;set;} public bool Pinned {get;set;} public bool Mini {get;set;}
        public double? X {get;set;} public double? Y {get;set;}
        public Preferences(){Pinned=true;Host="";Serial="";ProtectedCode="";}
        static string FilePath {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Mimilu","LayerLight","settings.json");}}
        internal static Preferences Load()
        {
            try{return new JavaScriptSerializer().Deserialize<Preferences>(File.ReadAllText(FilePath)) ?? new Preferences();}
            catch(IOException){return new Preferences();}
            catch(UnauthorizedAccessException){return new Preferences();}
            catch(ArgumentException){return new Preferences();}
            catch(InvalidOperationException){return new Preferences();}
        }
        internal void Save()
        {
            string file=FilePath,temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(temp,new JavaScriptSerializer().Serialize(this),Encoding.UTF8);
                if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
        internal string GetCode()
        {
            try{return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(ProtectedCode ?? ""),null,DataProtectionScope.CurrentUser));}
            catch(CryptographicException){return "";}catch(FormatException){return "";}
        }
        internal void StoreCode(string code,bool remember)
        {
            ProtectedCode=remember ? Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(code),null,DataProtectionScope.CurrentUser)) : "";
        }
    }
    internal sealed class ConnectDialog:Window
    {
        internal readonly TextBox Ip=new TextBox();
        internal string PairingHint {get;private set;}
        internal readonly PasswordBox Code=new PasswordBox();
        internal readonly CheckBox Remember=new CheckBox{Content="在這台電腦記住存取碼"};
        readonly TextBlock error=new TextBlock{Foreground=PrinterScene.Ink("9B463B"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,0)};
        internal ConnectDialog(Window owner,Preferences prefs,string code,bool showHelp=false)
        {
            if(owner!=null)Owner=owner;
            Title="連接 H2D";Width=358;SizeToContent=SizeToContent.Height;
            ResizeMode=ResizeMode.NoResize;WindowStartupLocation=WindowStartupLocation.CenterOwner;
            Background=PrinterScene.Ink("F6F5ED");Foreground=PrinterScene.Ink("253C32");
            FontFamily=new FontFamily("Segoe UI, Microsoft JhengHei UI");
            var panel=new StackPanel{Margin=new Thickness(22,16,22,19)};Content=panel;
            panel.Children.Add(new TextBlock{Text="連接你的 H2D",FontSize=21,FontWeight=FontWeights.Bold});
            panel.Children.Add(new TextBlock{Text="讓電腦與 H2D 連到同一個區域網路，再輸入機身網路設定顯示的兩項資料。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,2)});
            Input(panel,"印表機 IP 位址",Ip);Input(panel,"區網存取碼",Code);
            Ip.Text=prefs.Host;Code.Password=code;Code.MaxLength=128;
            PairingHint=prefs.Serial ?? "";
            Remember.IsChecked=!string.IsNullOrEmpty(prefs.ProtectedCode);
            Remember.Margin=new Thickness(0,13,0,0);panel.Children.Add(Remember);
            TextBox hint=null;
            if(PairingHint!=""){
                var reset=new Button{Content="重新配對",ToolTip="更換印表機時，重新輸入這台機器的存取碼",HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,8,0,0)};
                reset.Click+=delegate{PairingHint="";Code.Clear();Code.Focus();reset.Visibility=Visibility.Collapsed;};
                panel.Children.Add(reset);
            }else if(showHelp){
                var help=new StackPanel();
                help.Children.Add(new TextBlock{Text="先核對機身上的 IP。若韌體需要先指定機器，可在印表機的裝置資訊或 Bambu Studio 找到「序號」，再填入下方。",TextWrapping=TextWrapping.Wrap});
                hint=new TextBox();Input(help,"機身序號（選填）",hint);
                panel.Children.Add(new Expander{Header="自動辨識遇到問題？",Content=help,Margin=new Thickness(0,10,0,0)});
            }
            panel.Children.Add(error);
            var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,9,0,0)};
            var cancel=new Button{Content="取消",IsCancel=true,Padding=new Thickness(15,5,15,5)};
            var ok=new Button{Content="連線",IsDefault=true,Padding=new Thickness(18,5,18,5),Margin=new Thickness(8,0,0,0)};
            ok.Click+=delegate{
                IPAddress address;string ip=Ip.Text.Trim();
                if(!Regex.IsMatch(ip,@"^\d{1,3}(\.\d{1,3}){3}$") || !IPAddress.TryParse(ip,out address) || address.ToString()!=ip){error.Text="請輸入完整的 IPv4 位址。";Ip.Focus();return;}
                if(string.IsNullOrWhiteSpace(Code.Password)){error.Text="請輸入印表機的區網存取碼。";Code.Focus();return;}
                if(hint!=null && hint.Text.Trim()!=""){
                    if(!Regex.IsMatch(hint.Text.Trim(),@"^[A-Za-z0-9]{6,40}$")){error.Text="請核對選填的機身序號，或清空後自動辨識。";hint.Focus();return;}
                    PairingHint=hint.Text.Trim();
                }
                DialogResult=true;
            };
            actions.Children.Add(cancel);actions.Children.Add(ok);panel.Children.Add(actions);
            ContentRendered+=delegate{Ip.Focus();};
        }
        static void Input(Panel parent,string title,Control input)
        {
            var label=new Label{Content=title,Target=input,Padding=new Thickness(0,8,0,3),FontWeight=FontWeights.SemiBold};
            parent.Children.Add(label);input.Padding=new Thickness(7,5,7,5);input.FontSize=14;parent.Children.Add(input);
        }
    }
}
