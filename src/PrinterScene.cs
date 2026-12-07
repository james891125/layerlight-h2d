using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace LayerLight
{
    internal sealed class PrinterScene : FrameworkElement
    {
        internal Telemetry Data=new Telemetry();
        internal double Phase, Celebration;
        internal bool Moving, Online, Mini;
        static readonly Dictionary<string,Brush> colors=new Dictionary<string,Brush>();
        static readonly Dictionary<string,Pen> strokes=new Dictionary<string,Pen>();
        static readonly Typeface mono=new Typeface(new FontFamily("Consolas"),FontStyles.Normal,FontWeights.Normal,FontStretches.Normal);
        readonly DrawingGroup back=new DrawingGroup(), front=new DrawingGroup(), studio=new DrawingGroup();
        internal PrinterScene()
        {
            ClipToBounds=true;
            using(var dc=studio.Open()) Studio(dc);
            using(var dc=back.Open()) Back(dc);
            using(var dc=front.Open()) Front(dc);
            back.Freeze(); front.Freeze();studio.Freeze();
        }
        internal static Brush Ink(string hex)
        {
            Brush b;
            if(!colors.TryGetValue(hex,out b))
            {b=new SolidColorBrush((Color)ColorConverter.ConvertFromString("#"+hex)); b.Freeze(); colors[hex]=b;}
            return b;
        }
        static Pen Stroke(string hex,double w)
        {
            string key=hex+w.ToString(CultureInfo.InvariantCulture); Pen p;
            if(!strokes.TryGetValue(key,out p))
            {p=new Pen(Ink(hex),w);p.StartLineCap=p.EndLineCap=PenLineCap.Round;p.Freeze();strokes[key]=p;}
            return p;
        }
        static Brush Fade(string a,string b,bool vertical)
        {
            var x=new LinearGradientBrush(((SolidColorBrush)Ink(a)).Color,((SolidColorBrush)Ink(b)).Color,vertical?90:0);
            x.Freeze();return x;
        }
        static void Rect(DrawingContext d,string c,double x,double y,double w,double h,double r=0)
        {d.DrawRoundedRectangle(Ink(c),null,new Rect(x,y,w,h),r,r);}
        static void Strip(DrawingContext d,string c,double w,double x,double y,double u,double v)
        {d.DrawLine(Stroke(c,w),new Point(x,y),new Point(u,v));}
        static void Oval(DrawingContext d,string c,double x,double y,double rx,double ry)
        {d.DrawEllipse(Ink(c),null,new Point(x,y),rx,ry);}
        static void Poly(DrawingContext d,Brush b,params double[] p)
        {
            var g=new StreamGeometry();
            using(var s=g.Open())
            {
                s.BeginFigure(new Point(p[0],p[1]),true,true);
                for(int i=2;i<p.Length;i+=2)s.LineTo(new Point(p[i],p[i+1]),true,false);
            }
            g.Freeze();d.DrawGeometry(b,null,g);
        }
        static void Word(DrawingContext d,string s,string color,double size,double x,double y)
        {
            var f=new FormattedText(s,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,mono,size,Ink(color),1.0);
            d.DrawText(f,new Point(x,y));
        }
        static void Studio(DrawingContext d)
        {
            d.DrawRectangle(Fade("263F39","132923",true),null,new Rect(0,0,344,192));
            for(int x=7;x<344;x+=12)for(int y=6;y<192;y+=12)Oval(d,"426056",x,y,0.55,0.55);
            for(int x=-250;x<440;x+=23)Strip(d,"30483E",0.55,x,192,x+142,146);
            for(int x=0;x<630;x+=23)Strip(d,"30483E",0.55,x,192,x-142,146);
            for(int i=10;i>0;i--)Oval(d,"101F1B",170,167,62+i*2.9,6+i*.7);
        }
        static void Back(DrawingContext d)
        {
            // Rear glass, guides and interior of the chamber.
            Poly(d,Fade("8B9B91","52675D",false),101,29,212,37,212,166,101,156);
            Poly(d,Fade("203630","40574B",true),107,44,205,51,205,151,107,143);
            Poly(d,Ink("1B3029"),108,45,122,48,122,139,108,144);
            for(int x=126;x<204;x+=7)Strip(d,"394E43",.6,x,51,x,141);
            for(int k=0;k<2;k++){
                int x=k==0?116:197;
                Strip(d,"152721",3,x,48,x,145); Strip(d,"819286",1,x+1,49,x+1,144);
            }
            Strip(d,"B3D1B6",2,113,47,201,54);
            Strip(d,"DEE6C7",1,114,47,200,53.5);
            // Top glass and the right hand side of the enclosure.
            Poly(d,Fade("C0CABD","768B80",false),98,29,131,18,240,25,212,39);
            Poly(d,Ink("2B4038"),108,29,132,21,230,26,209,35);
            Poly(d,Fade("5B7165","344A40",false),115,28,133,22,225,27,209,33);
            Strip(d,"87988B",.8,124,28,215,33);
            Poly(d,Fade("7F9387","536D60",false),212,38,240,25,240,152,212,167);
            Poly(d,Fade("2C443B","192F28",true),217,46,236,38,236,131,217,141);
            Poly(d,Ink("3D564A"),219,47,230,42,219,76);
            for(int i=0;i<6;i++) Strip(d,"334D41",1,219,145+i*2,234,138+i*2);
            Rect(d,"14231D",105,155,13,7,2);Rect(d,"16251F",193,162,13,8,2);
            Poly(d,Ink("15251D"),227,155,237,150,237,155,227,160);
        }
        static void Front(DrawingContext d)
        {
            Poly(d,Fade("C6CFC2","879C8F",true),98,29,212,37,212,47,98,39);
            Poly(d,Fade("AAB9AC","819788",false),98,38,105,39,105,147,98,154);
            Poly(d,Fade("AAB9AC","798E80",false),205,46,212,46,212,164,205,156);
            Poly(d,Fade("A1B3A4","718B7C",true),98,146,212,155,212,167,98,157);
            Strip(d,"D5DCBF",.8,99,30,210,38);
            Strip(d,"506B5A",1.2,104,145,205,153);
            Poly(d,Ink("293E34"),192,87,198,87.5,198,111,192,110.5);
            Strip(d,"9DB3A0",1,194,89,194,108);
            Poly(d,Ink("1D3028"),105,30.5,126,32,126,42,105,40.5);
            Poly(d,Ink("4B695B"),107,32.5,124,33.5,124,39.8,107,38.5);
            Strip(d,"D6E8C6",1,109,35,115,35.4); Strip(d,"FC9F75",1.3,109,37,120,37.7);
            Word(d,"H2D","253D31",6.8,175,151.9);
        }
        static double Radius(double t)
        {
            // A fluted vase with a bellied base and a narrow neck.
            return 13+9*Math.Sin(Math.PI*Math.Min(1,t*1.35))-5*Math.Exp(-Math.Pow((t-.81)/.12,2))+3*t;
        }
        protected override void OnRender(DrawingContext d)
        {
            if(ActualWidth<=0 || ActualHeight<=0) return;
            if(Mini){
                double scale=Math.Min(ActualWidth/192,ActualHeight/170);
                d.PushTransform(new MatrixTransform(scale,0,0,scale,(ActualWidth-334*scale)/2,2-10*scale));
            }else{
                d.PushTransform(new ScaleTransform(ActualWidth/344,ActualHeight/192));
                d.DrawDrawing(studio);
            }
            d.DrawDrawing(back);
            double ratio=Data.Height, bed=99+ratio*46;
            Poly(d,Ink("172820"),108,bed+3,185,bed+9,202,bed+1,126,bed-5);
            Poly(d,FadeBed,108,bed,184,bed+6,201,bed-2,126,bed-8);
            Strip(d,"AAB499",1,110,bed,184,bed+5.9);
            for(int i=0;i<7;i++) Strip(d,"71806B",.55,119+i*10,bed-3+i*.65,129+i*10,bed-7+i*.65);
            double cx=155, layerBase=bed-2, top=layerBase-ratio*46;
            if(ratio>0)
            {
                double height=ratio*46;
                int rings=Math.Max(1,(int)Math.Ceiling(height/1.8));
                for(int i=0;i<=rings;i++)
                {
                    double fraction=(double)i/rings,t=ratio*fraction, y=layerBase-fraction*height;
                    double rad=Radius(t);
                    Oval(d,i%2==0?"C86F4E":"DD8461",cx,y,rad,rad*.19);
                    Oval(d,"E89D75",cx-3,y-.4,rad*.62,rad*.11);
                }
                double rim=Radius(ratio);
                Oval(d,"FFC49B",cx,top,rim,rim*.19);
                Oval(d,"995D45",cx,top-.2,rim*.73,rim*.12);
            }
            bool deposited=ratio>0 && Data.State!="FINISH";
            double rimRadius=Radius(ratio)*.88;
            double tipOffset=Data.Active==1?-4.5:4.5;
            double tipX=deposited?cx+Math.Sin(Phase)*rimRadius:cx+27;
            double hy=deposited?top+Math.Cos(Phase)*rimRadius*.17:78;
            double hx=tipX-tipOffset;
            if(Moving && deposited && (Data.Active==0 || Data.Active==1))
            {
                // The warm bead follows the same ellipse as the active nozzle tip.
                double x=tipX,y=hy;
                for(int i=1;i<=8;i++)
                {
                    double angle=Phase-i*.12;
                    double nextX=cx+Math.Sin(angle)*rimRadius,nextY=top+Math.Cos(angle)*rimRadius*.17;
                    Strip(d,i<4?"FFE3A9":"EEAB80",1.15,x,y,nextX,nextY);
                    x=nextX;y=nextY;
                }
            }
            Strip(d,"172922",5,109,hy-20-(hx-109)*.07,202,hy-20+(202-hx)*.07);
            Strip(d,"92A496",1.2,109,hy-21-(hx-109)*.07,202,hy-21+(202-hx)*.07);
            var cable=new StreamGeometry();
            using(var c=cable.Open()){c.BeginFigure(new Point(128,49),false,false);c.BezierTo(new Point(121,67),new Point(hx-6,48),new Point(hx,hy-21),true,false);}
            d.DrawGeometry(null,Stroke("B4BD9E",2.1),cable);
            Rect(d,"263B32",hx-10,hy-22,19,17,2.8); Rect(d,"607368",hx-9,hy-21,16,10,2);
            for(int k=-5;k<5;k+=3)Strip(d,"334A3C",1,hx+k,hy-18,hx+k-1,hy-14);
            int active=Data.Active;
            Poly(d,Ink(active==1?"FFD39C":"829184"),hx-7,hy-6,hx-2,hy-6,hx-4.5,hy);
            Poly(d,Ink(active==0?"FFD39C":"829184"),hx+2,hy-6,hx+7,hy-6,hx+4.5,hy);
            if(Moving && deposited && (active==0 || active==1)) Oval(d,"FFE3A9",tipX,hy,1.2,.7);
            d.DrawDrawing(front);
            // Scale at the right makes even a small height change legible.
            if(!Mini){
            for(int i=0;i<=16;i++){
                double y=58+i*4.25; Strip(d,i%4==0?"9BAB93":"596F60",.8,283,y,283+(i%4==0?7:3),y);
            }
            Word(d,"Z","B4C4AE",9,281,42);
            if(Data.Total>0 && Data.Layer>=0 && Data.HasJob){
                double mark=126-ratio*68;
                Poly(d,Ink("FFBA8F"),280,mark,275,mark-2.7,275,mark+2.7);
            }
            Word(d,"L","B8C8B6",9,41,86);Word(d,"R","B8C8B6",9,41,103);
            Oval(d,active==1?"FFB98E":"51695A",54,91,2.5,2.5);
            Oval(d,active==0?"FFB98E":"51695A",54,108,2.5,2.5);
            }
            if(Data.State=="FINISH" && Online)
            {
                double x=Mini?231:251,y=152-Math.Sin(Celebration*Math.PI)*5;
                Strip(d,"CE946C",2,x-6,y-7,x-9,y-17);Strip(d,"CE946C",1.6,x-9,y-13,x-13,y-15);
                Strip(d,"CE946C",2,x+5,y-7,x+8,y-18);Strip(d,"CE946C",1.6,x+7,y-13,x+12,y-15);
                Oval(d,"B67954",x-10,y-4,5,2.8);Oval(d,"C99066",x+10,y-4,5,2.8);
                Oval(d,"DCA67E",x,y,10,9);Oval(d,"F7CEA8",x,y+4,6.3,4.7);
                Oval(d,"354237",x-4,y,1,1.3);Oval(d,"354237",x+4,y,1,1.3);
                Oval(d,"674C3F",x,y+3,1.8,1.3);
            }
            if(Celebration>0 && Data.State=="FINISH" && Online) 
            {
                double k=1-Celebration;
                for(int i=0;i<12;i++){
                    double a=i*2.4,r=10+42*k;
                    double x=173+Math.Cos(a)*r*1.6,y=45+Math.Sin(a)*r*.7+14*k*k;
                    Strip(d,i%2==0?"FFD4A3":"A7C8A9",1.8,x,y,x+2*Math.Cos(a),y+3*Math.Sin(a));
                }
            }
            d.Pop();
        }
        static readonly Brush FadeBed=Fade("929C82","60725E",false);
    }
}
