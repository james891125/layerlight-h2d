using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LayerLight
{
    internal static class Checks
    {
        static int count;
        static void Check(bool condition,string title)
        {if(!condition)throw new Exception(title);count++;Console.WriteLine("PASS "+title);}
        static void Push(Telemetry t,string fields){t.Apply(Telemetry.Parse("{\"print\":{"+fields+"}}"));}
        static void Model()
        {
            var t=new Telemetry();
            Push(t,"\"gcode_state\":\"RUNNING\",\"mc_percent\":83");
            Check(t.Percent==83 && t.Height==0 && t.Layer==-1,"missing layers stay unknown");
            Push(t,"\"layer_num\":128,\"total_layer_num\":320,\"mc_remaining_time\":72,\"subtask_id\":\"42\"");
            Check(t.Height==.4 && t.Percent==83 && t.Remaining=="1 小時 12 分","late join and independent counters");
            Push(t,"\"device\":{\"extruder\":{\"state\":18,\"info\":[{\"id\":0,\"temp\":14418135},{\"id\":1,\"temp\":14418140}]},\"bed\":{\"info\":{\"temp\":3932220}}}");
            Check(t.Active==1 && t.Left==220 && t.Right==215 && t.Bed==60,"dual nozzle and bed temperatures");
            Push(t,"\"device\":{\"extruder\":{\"state\":242}}");
            Check(t.Label=="切換噴嘴中" && !t.Printing,"switching extruders halts trace");
            Push(t,"\"layer_num\":129,\"gcode_state\":\"PAUSE\",\"stg_cur\":6");
            Check(t.Total==320 && t.Layer==129 && t.Label=="等待補料" && !t.Printing,"delta merge and pause reason");
            Push(t,"\"gcode_state\":\"RUNNING\",\"subtask_id\":\"69\",\"layer_num\":1");
            Check(t.Layer==1 && t.Total==-1 && t.Percent==-1,"new job drops prior counters");
            Push(t,"\"gcode_state\":\"PREPARE\",\"stage\":{\"_id\":1}");
            Check(t.Label=="平台調平中","nested preparation stage");
            Push(t,"\"gcode_state\":\"FINISH\"");Check(t.Height==1 && !t.Printing,"finished model");
            Push(t,"\"gcode_state\":\"IDLE\"");Check(t.Height==0 && !t.HasJob,"clear idle model");
            var prefs=new Preferences();string temp=Guid.NewGuid().ToString("N");prefs.StoreCode(temp,true);
            Check(prefs.ProtectedCode!=temp && prefs.GetCode()==temp,"Windows credential protection round trip");
            prefs.StoreCode(temp,false);Check(prefs.ProtectedCode=="","optional credential removal");
            Check(PrinterLink.ReadRoots().Count>=3,"embedded Bambu certificate authorities");
        }
        static async Task Network(string root)
        {
            var info=new ProcessStartInfo("python","-u \""+Path.Combine(root,"tests","broker.py")+"\"")
                {UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true};
            using(var broker=Process.Start(info))
            using(var stop=new CancellationTokenSource(TimeSpan.FromSeconds(24)))
            {
                int port=int.Parse(broker.StandardOutput.ReadLine());
                var trust=new X509Certificate2Collection(new X509Certificate2(Convert.FromBase64String(broker.StandardOutput.ReadLine())));
                bool rejected=false;
                try{await new PrinterLink("127.0.0.1","DIFFERENT",Guid.NewGuid().ToString(),s=>{},p=>{},trust,port).Listen(stop.Token);}
                catch(AuthenticationException){rejected=true;}
                Check(rejected,"TLS rejects different printer serial");
                rejected=false;
                try{await new PrinterLink("127.0.0.1","",Guid.NewGuid().ToString(),s=>{},p=>{},new X509Certificate2Collection(),port).Listen(stop.Token);}
                catch(AuthenticationException){rejected=true;}
                Check(rejected,"first pairing rejects unknown certificate authority before login");
                int paired=0;bool denied=false;string serial=null;
                try{await new PrinterLink("127.0.0.1","",Guid.NewGuid().ToString(),s=>{},p=>{},trust,port,onPaired:s=>paired++).Listen(stop.Token);}
                catch(Exception e){denied=e.Message.Contains("存取碼");}
                Check(denied && paired==0,"unsuccessful login cannot save a pairing");
                var t=new Telemetry();var observed=new List<string>();
                var link=new PrinterLink("127.0.0.1","",Guid.NewGuid().ToString(),s=>{
                    observed.Add(s);
                    if(s=="等待機器資料")t=new Telemetry();
                },p=>{
                    t.Apply(p);observed.Add(t.Label+" "+t.Layer);
                    if(t.Layer==151)stop.Cancel();
                },trust,port,onPaired:s=>{paired++;serial=s;});
                await link.Run(stop.Token);
                Check(paired==1 && serial=="DEMOH2D01","first connection identifies printer automatically and reuses pairing on reconnect");
                Check(observed.Contains("等待機器資料") && observed.Contains("列印中 128") && observed.Contains("列印中 129"),"TLS, MQTT subscribe, snapshot and incremental report");
                Check(observed.Contains("等待補料 129") && observed.Contains("收不到狀態，請檢查電源、IP 及區網連線") && observed.Contains("列印中 151"),"loss, reconnect, fresh mid-job state");
                Check(broker.WaitForExit(5000) && broker.ExitCode==0,"fixture accepted only status request");
            }
        }
        static void Render(Widget w,string path,double scale)
        {
            var surface=w.Get<Grid>("Layout");
            surface.Measure(new Size(w.Window.Width,double.PositiveInfinity));
            surface.Arrange(new Rect(0,0,w.Window.Width,surface.DesiredSize.Height));
            surface.UpdateLayout();
            var shot=new RenderTargetBitmap((int)Math.Ceiling(surface.ActualWidth*scale),(int)Math.Ceiling(surface.ActualHeight*scale),96*scale,96*scale,PixelFormats.Pbgra32);
            shot.Render(surface);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(shot));
            using(var f=File.Create(path))encoder.Save(f);
        }
        static void UI(string root)
        {
            var setup=new ConnectDialog(null,new Preferences(),""){ShowInTaskbar=false,ShowActivated=false,Opacity=0};
            var inputs=(StackPanel)setup.Content;
            Check(inputs.Children.OfType<TextBox>().Count()==1 && inputs.Children.OfType<PasswordBox>().Count()==1 && !inputs.Children.OfType<Expander>().Any(),"first connection offers only IP and access code");
            setup.Ip.Text="127.0.0.1";setup.Code.Password=Guid.NewGuid().ToString("N");
            setup.Dispatcher.BeginInvoke(new Action(delegate{
                var submit=inputs.Children.OfType<StackPanel>().Last().Children.OfType<Button>().Single(b=>b.IsDefault);
                submit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));if(setup.IsVisible)setup.Close();
            }));
            Check(setup.ShowDialog()==true && setup.PairingHint=="","connection form submits without a serial number");
            var w=new Widget(new Preferences(),false);
            var scene=w.Scene;
            Check(w.Current.Layer==128 && scene.Moving,"default demo entry");
            w.Get<Button>("More").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(w.Get<Border>("Details").Visibility==Visibility.Visible && w.Get<TextBlock>("TaskName").Text.Contains("花瓶"),"details button");
            w.Get<Button>("More").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            w.Get<Button>("Pin").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!w.Window.Topmost,"unpin button");w.Get<Button>("Pin").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            foreach(string name in Widget.Scenarios){
                w.SetDemo(name,false);
                Check(scene.Moving==(name=="列印中"),"demo mode "+name);
            }
            w.SetDemo("列印中",false);
            var before=w.Scene.Phase;Thread.Sleep(55);w.Tick();
            Check(w.Scene.Phase!=before,"animated head");
            w.SetDemo("連線中斷",false);before=w.Scene.Phase;w.Tick();
            Check(before==w.Scene.Phase && w.Get<TextBlock>("Notice").Text.Contains("最後更新"),"disconnect freezes scene and shows time");
            w.SetDemo("列印中",false);
            w.Get<Button>("Tiny").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(w.Get<StackPanel>("MiniView").Visibility==Visibility.Visible && w.Get<TextBlock>("MiniText").Text.Contains("128 / 320"),"transparent mini view and progress");
            Render(w,Path.Combine(root,"迷你預覽.png"),2);
            w.SetMini(false);
            Check(w.Get<Border>("Card").Visibility==Visibility.Visible && w.Window.Width==348,"restore regular view");
            string dir=Environment.GetEnvironmentVariable("LAYERLIGHT_FRAMES");
            if(!string.IsNullOrEmpty(dir)){
                Directory.CreateDirectory(dir);
                for(int i=0;i<68;i++){
                    var watch=Stopwatch.StartNew();w.Tick();Render(w,Path.Combine(dir,i.ToString("D3")+".png"),1.5);
                    int delay=Math.Max(0,66-(int)watch.ElapsedMilliseconds);Thread.Sleep(delay);
                }
                Check(w.Current.Layer>=129,"animated demo advances a layer");
            }else{
                for(int i=0;i<17;i++){Thread.Sleep(197);w.Tick();}
                Check(w.Current.Layer>=129,"animated demo advances a layer");
            }
            Render(w,Path.Combine(root,"預覽.png"),2);
            Check(w.Scene.ActualWidth>300 && w.Scene.ActualHeight==176,"offscreen layout and screenshot");
        }
        [STAThread] internal static int Main(string[] args)
        {
            try{
                Model();Network(args[0]).GetAwaiter().GetResult();
                string output=Path.Combine(Path.GetTempPath(),"LayerLight-UI-Checks");
                Directory.CreateDirectory(output);UI(output);
                Console.WriteLine(count+" checks passed");return 0;
            }catch(Exception e){Console.Error.WriteLine(e);return 1;}
        }
    }
}
