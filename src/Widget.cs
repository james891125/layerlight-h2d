using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

[assembly: AssemblyFileVersion("1.2.0.0")]
namespace LayerLight
{
    internal sealed class Widget
    {
        internal readonly Window Window;
        internal readonly PrinterScene Scene=new PrinterScene();
        readonly PrinterScene tinyScene=new PrinterScene{Mini=true};
        internal Telemetry Current=new Telemetry();
        readonly Preferences prefs;
        readonly bool persist;
        readonly DispatcherTimer timer=new DispatcherTimer(DispatcherPriority.Background);
        readonly Stopwatch clock=Stopwatch.StartNew();
        readonly TextBlock mode, state, percent, layers, eta, notice, task, temps, last;
        readonly Button connect, demoMenu, more, pin;
        readonly Border details, fill;
        readonly Grid meter;
        readonly Ellipse lamp;
        CancellationTokenSource connection;
        string sessionCode="", linkStatus="", demoState="", storageNotice="";
        bool demo=true, expanded, liveReady, showPairingHelp;
        double prevTime, layerClock, finishedAt=-10;
        const double DemoLayerSeconds=3;
        internal static readonly string[] Scenarios={"列印中","加熱中","平台調平","換料中","等待補料","已暫停","連線中斷","列印完成","待機中"};
        internal Widget(Preferences preferences,bool writeSettings)
        {
            prefs=preferences;persist=writeSettings;
            using(var resource=Assembly.GetExecutingAssembly().GetManifestResourceStream("Widget.xaml"))
                Window=(Window)XamlReader.Load(resource);
            Window.Topmost=prefs.Pinned;
            mode=Get<TextBlock>("Mode");state=Get<TextBlock>("StateText");percent=Get<TextBlock>("PercentText");
            layers=Get<TextBlock>("Layers");eta=Get<TextBlock>("Eta");notice=Get<TextBlock>("Notice");
            task=Get<TextBlock>("TaskName");temps=Get<TextBlock>("Temps");last=Get<TextBlock>("Last");
            connect=Get<Button>("Connect");demoMenu=Get<Button>("DemoMenu");more=Get<Button>("More");pin=Get<Button>("Pin");
            details=Get<Border>("Details");fill=Get<Border>("Fill");meter=Get<Grid>("Meter");lamp=Get<Ellipse>("Lamp");
            Get<Border>("SceneHost").Child=Scene;
            Get<Border>("MiniHost").Child=tinyScene;
            var mini=Get<StackPanel>("MiniView");
            Point down=new Point();bool armed=false;
            mini.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){down=e.GetPosition(Window);armed=true;mini.CaptureMouse();e.Handled=true;};
            mini.MouseMove+=delegate(object sender,MouseEventArgs e){
                if(!armed || e.LeftButton!=MouseButtonState.Pressed)return;
                var delta=e.GetPosition(Window)-down;
                if(Math.Abs(delta.X)<SystemParameters.MinimumHorizontalDragDistance && Math.Abs(delta.Y)<SystemParameters.MinimumVerticalDragDistance)return;
                armed=false;mini.ReleaseMouseCapture();Window.DragMove();
            };
            mini.MouseLeftButtonUp+=delegate{bool restore=armed;armed=false;mini.ReleaseMouseCapture();if(restore)SetMini(false);};
            Get<Button>("Tiny").Click+=delegate{SetMini(true);};
            Get<Grid>("TitleBar").MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                if(e.ButtonState==MouseButtonState.Pressed) Window.DragMove();
            };
            Get<Button>("Exit").Click+=delegate{Window.Close();};
            Get<Button>("Min").Click+=delegate{Window.WindowState=WindowState.Minimized;};
            pin.Click+=delegate{Window.Topmost=!Window.Topmost;prefs.Pinned=Window.Topmost;Save();Refresh();};
            more.Click+=delegate{Expand();};Get<Grid>("StageArea").MouseLeftButtonUp+=delegate{Expand();};
            connect.Click+=delegate{Configure();};demoMenu.Click+=delegate{OpenDemoMenu();};
            meter.SizeChanged+=delegate{UpdateMeter();};
            timer.Interval=TimeSpan.FromMilliseconds(50);timer.Tick+=delegate{Tick();};
            Window.StateChanged+=delegate{
                if(Window.WindowState==WindowState.Minimized)timer.Stop();
                else {prevTime=clock.Elapsed.TotalSeconds;timer.Start();}
            };
            Window.Loaded+=delegate{Place();timer.Start();};
            Window.Closed+=delegate{timer.Stop();StopConnection();prefs.X=Window.Left;prefs.Y=Window.Top;Save();};
            sessionCode=prefs.GetCode();
            if(persist && prefs.AutoLive && sessionCode!="") StartLive(prefs.Serial,true);
            else SetDemo("列印中",false);
            if(prefs.Mini)SetMini(true);
        }
        internal T Get<T>(string key) where T:class{return (T)Window.FindName(key);}
        internal void SetMini(bool small)
        {
            prefs.Mini=small;Window.Width=small?260:348;
            Get<Border>("Card").Visibility=small?Visibility.Collapsed:Visibility.Visible;
            Get<StackPanel>("MiniView").Visibility=small?Visibility.Visible:Visibility.Collapsed;
            Window.UpdateLayout();
            if(!small && Window.IsLoaded)
            {
                var area=SystemParameters.WorkArea;
                if(Window.Left>=area.Left && Window.Left<area.Right)Window.Left=Math.Min(Window.Left,area.Right-Window.Width);
                if(Window.Top>=area.Top && Window.Top<area.Bottom)Window.Top=Math.Min(Window.Top,area.Bottom-Window.ActualHeight);
            }
            if(Window.IsLoaded)Save();
            Refresh();
        }
        void Place()
        {
            Rect area=SystemParameters.WorkArea;
            double width=Window.ActualWidth,height=Window.ActualHeight;
            // A monitor may have been removed since the previous session.
            var desktop=new Rect(SystemParameters.VirtualScreenLeft,SystemParameters.VirtualScreenTop,SystemParameters.VirtualScreenWidth,SystemParameters.VirtualScreenHeight);
            var saved=new Rect(prefs.X ?? area.Right-width-16,prefs.Y ?? area.Bottom-height-14,width,height);
            if(!desktop.Contains(new Rect(saved.Left+12,saved.Top+8,70,25))) saved=new Rect(area.Right-width-16,area.Bottom-height-14,width,height);
            Window.Left=saved.Left;Window.Top=saved.Top;
        }
        void Expand()
        {
            expanded=!expanded;
            details.Visibility=expanded?Visibility.Visible:Visibility.Collapsed;
            more.Content=expanded?"收合 ▴":"詳情 ▾";
            Window.UpdateLayout();
            if(expanded && Window.IsLoaded && Window.Top>=SystemParameters.WorkArea.Top && Window.Top<SystemParameters.WorkArea.Bottom
                && Window.Top+Window.ActualHeight>SystemParameters.WorkArea.Bottom) Window.Top=Math.Max(SystemParameters.WorkArea.Top,SystemParameters.WorkArea.Bottom-Window.ActualHeight);
        }
        void Configure()
        {
            var dialog=new ConnectDialog(Window,prefs,sessionCode,showPairingHelp);
            if(dialog.ShowDialog()!=true)return;
            prefs.Host=dialog.Ip.Text.Trim();
            if(dialog.PairingHint!=prefs.Serial)prefs.Serial="";
            sessionCode=dialog.Code.Password;
            bool remember=dialog.Remember.IsChecked==true;
            prefs.StoreCode(sessionCode,false);prefs.AutoLive=false;
            Save();StartLive(dialog.PairingHint,remember);
        }
        void Save()
        {
            if(!persist)return;
            try{prefs.Save();storageNotice="";}
            catch(IOException){storageNotice="設定尚未儲存，請檢查磁碟空間或目錄權限。";}
            catch(UnauthorizedAccessException){storageNotice="設定尚未儲存，無法寫入使用者設定目錄。";}
        }
        void StopConnection()
        {
            var old=connection;connection=null;
            if(old!=null)old.Cancel();
        }
        void StartLive(string expectedSerial,bool remember)
        {
            StopConnection();demo=false;liveReady=false;showPairingHelp=false;linkStatus="連線中";Current=new Telemetry();
            var source=new CancellationTokenSource();connection=source;
            Telemetry pending=null;
            Action<Action> post=action=>{
                if(!Window.Dispatcher.HasShutdownStarted)Window.Dispatcher.BeginInvoke(new Action(delegate{if(connection==source)action();}));
            };
            var link=new PrinterLink(prefs.Host,expectedSerial,sessionCode,
                s=>post(delegate{if(s==PrinterLink.DiscoveryFailure)showPairingHelp=true;liveReady=false;linkStatus=s;pending=new Telemetry();Refresh();}),
                p=>post(delegate{
                    if(pending==null)pending=new Telemetry();
                    string prior=Current.State;
                    if(!pending.Apply(p) || pending.State=="")return;
                    Current=pending;liveReady=true;linkStatus="";
                    if(Current.State=="FINISH" && prior!="FINISH")finishedAt=clock.Elapsed.TotalSeconds;
                    Refresh();
                }),onPaired:serial=>post(delegate{
                    showPairingHelp=false;prefs.Serial=serial;
                    prefs.StoreCode(sessionCode,remember);prefs.AutoLive=remember;Save();
                }));
            Task.Run(async delegate{try{await link.Run(source.Token).ConfigureAwait(false);}finally{source.Dispose();}});
            Refresh();
        }
        void OpenDemoMenu()
        {
            var menu=new ContextMenu{PlacementTarget=demoMenu,Placement=System.Windows.Controls.Primitives.PlacementMode.Top};
            foreach(string entry in Scenarios)
            {
                string value=entry;
                var item=new MenuItem{Header=value,IsCheckable=true,IsChecked=demo && value==demoState};
                item.Click+=delegate{SetDemo(value,true);};menu.Items.Add(item);
            }
            menu.IsOpen=true;
        }
        internal void SetDemo(string scenario,bool save)
        {
            bool fresh=!demo || Current.Total<=0 || Current.Layer<=0 || Current.Layer>=Current.Total;
            StopConnection();demo=true;demoState=scenario;liveReady=false;linkStatus="";layerClock=0;
            if(fresh)Current=new Telemetry{Layer=128,Total=320,Percent=43,Minutes=72,Active=0,Right=218,Left=155,Bed=60,Name="螺旋花瓶"};
            if(save){prefs.AutoLive=false;Save();}
            Current.State="RUNNING";Current.Stage=0;
            switch(scenario)
            {
                case "加熱中":case "平台調平":
                    Current.State="PREPARE";Current.Stage=scenario=="加熱中"?2:1;
                    Current.Layer=0;Current.Percent=0;Current.Minutes=125;break;
                case "換料中":Current.Stage=4;Current.Active=15;break;
                case "等待補料":Current.State="PAUSE";Current.Stage=6;break;
                case "已暫停":Current.State="PAUSE";Current.Stage=16;break;
                case "連線中斷":linkStatus="展示斷線";break;
                case "列印完成":Current.State="FINISH";Current.Layer=Current.Total;Current.Percent=100;Current.Minutes=0;finishedAt=clock.Elapsed.TotalSeconds;break;
                case "待機中":Current.State="IDLE";Current.Layer=Current.Total=Current.Percent=Current.Minutes=-1;Current.Left=Current.Right=Current.Bed=24;break;
                default:Current.Active=Current.Active==15?1:Current.Active;break;
            }
            if(scenario!="連線中斷" || Current.Updated==default(DateTime))Current.Updated=DateTime.Now;
            Refresh();
        }
        internal void Tick()
        {
            double now=clock.Elapsed.TotalSeconds,dt=Math.Max(0,Math.Min(.25,now-prevTime));prevTime=now;
            bool repaint=false;
            if(Scene.Moving)
            {
                Scene.Phase=(Scene.Phase+dt*2.9)%(2*Math.PI);
                if(demo)
                {
                    layerClock+=dt;
                    if(layerClock>=DemoLayerSeconds){
                        layerClock-=DemoLayerSeconds;Current.Layer++;
                        Current.Percent=43+(Current.Layer-128)*57/192;
                        Current.Minutes=(int)Math.Ceiling((320-Current.Layer)*72/192.0);Current.Updated=DateTime.Now;
                        if(Current.Layer>=Current.Total){SetDemo("列印完成",false);return;}
                        Refresh();
                    }
                }
                repaint=true;
            }
            double celebrate=Math.Max(0,1-(now-finishedAt)/2);
            if(celebrate!=Scene.Celebration){Scene.Celebration=celebrate;repaint=true;}
            if(repaint){tinyScene.Phase=Scene.Phase;tinyScene.Celebration=Scene.Celebration;(prefs.Mini?tinyScene:Scene).InvalidateVisual();}
        }
        void UpdateMeter()
        {
            double ratio=Current.HasJob && Current.Percent>=0?Math.Min(1,Current.Percent/100.0):0;
            fill.Width=Math.Max(0,meter.ActualWidth*ratio);
        }
        static string Degree(int n){return n>=0 && n<=500?n+"°":"—";}
        internal void Refresh()
        {
            bool offline=linkStatus!="";
            Scene.Data=Current;Scene.Online=!offline;Scene.Moving=!offline && (demo || liveReady) && Current.Printing && Current.Height>0;
            tinyScene.Data=Current;tinyScene.Online=Scene.Online;tinyScene.Moving=Scene.Moving;tinyScene.Phase=Scene.Phase;
            (prefs.Mini?tinyScene:Scene).InvalidateVisual();
            mode.Text=demo?"動畫展示":"實機 · 區域網路";
            mode.ToolTip=demo?"使用範例資料":"接收 H2D 狀態";
            pin.Background=Window.Topmost?PrinterScene.Ink("DFE7D9"):Brushes.Transparent;
            pin.ToolTip=Window.Topmost?"已置頂，點一下取消":"點一下置頂";
            connect.Content=demo?"連接 H2D":"連線設定";
            state.Text=offline?(linkStatus=="等待機器資料" || linkStatus=="連線中"?linkStatus:"連線中斷"):Current.Label;
            lamp.Fill=PrinterScene.Ink(offline || Current.State=="FAILED"?"A46A55":Current.Printing || Current.State=="FINISH"?"638566":"C2975D");
            percent.Text=Current.HasJob && Current.Percent>=0 && Current.Percent<=100?Current.Percent+"%":"—";
            layers.Text=Current.HasJob?(Current.Layer>=0?Current.Layer.ToString():"—")+" / "+(Current.Total>0?Current.Total.ToString():"—"):"—";
            eta.Text=Current.Remaining;UpdateMeter();
            Get<TextBlock>("MiniText").Text=(demo?"展示 · ":"")+state.Text+(Current.HasJob?" · "+layers.Text+" 層":"")+
                (!offline && Current.HasJob && Current.Minutes>=0 && Current.State!="FINISH"?" · 剩 "+eta.Text:"");
            string message="";
            if(offline && linkStatus!="連線中" && linkStatus!="等待機器資料")
                message=demo?"展示斷線 · 畫面停在最後一筆資料":linkStatus+"。稍後自動重連。";
            if(offline && Current.Updated!=default(DateTime))message+=(message==""?"":"　")+"最後更新 "+Current.Updated.ToString("HH:mm:ss");
            if(storageNotice!="")message+=(message==""?"":"　")+storageNotice;
            notice.Text=message;notice.Visibility=message==""?Visibility.Collapsed:Visibility.Visible;
            task.Text=Current.HasJob?(Current.Name!=""?Current.Name:Current.File!=""?Current.File:"任務名稱未回報"):"目前無任務資料";
            string side=Current.Active==0?"右噴嘴":Current.Active==1?"左噴嘴":Current.Active==15?"切換中":"未回報";
            temps.Text="左噴嘴 "+Degree(Current.Left)+"　右噴嘴 "+Degree(Current.Right)+"　熱床 "+Degree(Current.Bed);
            last.Text="啟用："+side+"　更新："+(Current.Updated==default(DateTime)?"—":Current.Updated.ToString("HH:mm:ss"));
        }
    }
    internal static class Entry
    {
        [STAThread] internal static void Main()
        {
            bool first;
            using(var one=new Mutex(true,@"Local\Mimilu.LayerLight.H2D",out first)){
                if(!first){MessageBox.Show("層光已開啟，可從工作列切換到小工具。","層光");return;}
                var app=new Application();
                var widget=new Widget(Preferences.Load(),true);
                app.Run(widget.Window);
            }
        }
    }
}
