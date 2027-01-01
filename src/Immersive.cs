using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AzurLaneL2D
{
    // Reference coordinates are in a 1280 x 720 home screen. Keep the groups
    // attached to their respective screen edges even on ultrawide displays.
    internal static class HarborArt
    {
        public static float Scale(Size size) { return Math.Min(size.Width / 1280f, size.Height / 720f); }

        private static Bitmap Layer(int w, int h)
        {
            return new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        }

        private static GraphicsPath Rounded(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            path.AddArc(r.Left, r.Top, d, d, 180, 90);
            path.AddArc(r.Right-d, r.Top, d, d, 270, 90);
            path.AddArc(r.Right-d, r.Bottom-d, d, d, 0, 90);
            path.AddArc(r.Left, r.Bottom-d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static readonly Color Ink = Color.FromArgb(31, 43, 62);
        private static readonly Color Glass = Color.FromArgb(174, 14, 22, 34);
        private static readonly Color Ice = Color.FromArgb(242, 248, 250, 254);
        private static readonly Color Line = Color.FromArgb(110, Color.White);

        private static void Plate(Graphics g, float x, float y, float w, float h, float radius, Color fill,
            Color edge = default(Color), float stroke = 1)
        {
            using (var path = Rounded(new RectangleF(x, y, w, h), radius))
            using (var brush = new SolidBrush(fill))
            using (var pen = new Pen(edge, stroke))
            {
                g.FillPath(brush, path);
                if (edge.A > 0) g.DrawPath(pen, path);
            }
        }

        private static void Label(Graphics g, string text, float x, float y, float w, float h, float px,
            Color color, string family = "Microsoft YaHei UI", StringAlignment align = StringAlignment.Center)
        {
            using (var fmt = new StringFormat { Alignment = align, LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            using (var font = new Font(family, px, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(color))
                g.DrawString(text, font, brush, new RectangleF(x, y, w, h), fmt);
        }

        private static void Diamond(Graphics g, float x, float y, string value)
        {
            var state = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform(45);
            Plate(g, -10, -10, 20, 20, 1, Color.FromArgb(233, 195, 77, 50), Ice);
            g.RotateTransform(-45);
            Label(g, value, -10, -10, 20, 20, 13, Color.White, "Arial");
            g.Restore(state);
        }

        // Consistent 32-unit line icons, drawn once into the cached HUD texture.
        private static void Symbol(Graphics g, string kind, float x, float y, float size, Color ink)
        {
            var state = g.Save();
            g.TranslateTransform(x, y);
            g.ScaleTransform(size / 32, size / 32);
            using (var p = new Pen(ink, 2.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var b = new SolidBrush(ink))
            {
                switch (kind)
                {
                    case "SHOP":
                        g.DrawLines(p, new[] { new Point(2,5), new Point(6,5), new Point(10,21), new Point(26,21) });
                        g.FillPolygon(b, new[] { new Point(7,9), new Point(30,9), new Point(26,18), new Point(9,18) });
                        g.FillEllipse(b, 9,24,5,5); g.FillEllipse(b, 22,24,5,5); break;
                    case "DOCK":
                        g.DrawEllipse(p, 13,2,6,6); g.DrawLine(p,16,8,16,29); g.DrawLine(p,9,12,23,12);
                        g.DrawArc(p,3,7,26,21,15,150);
                        g.DrawLines(p,new[] { new Point(2,23),new Point(3,18),new Point(8,20) });
                        g.DrawLines(p,new[] { new Point(24,20),new Point(29,18),new Point(30,23) }); break;
                    case "STORAGE":
                        g.DrawPolygon(p,new[] { new Point(3,8),new Point(16,3),new Point(29,8),
                            new Point(29,23),new Point(16,29),new Point(3,23) });
                        g.DrawLine(p,3,8,16,14); g.DrawLine(p,16,14,29,8); g.DrawLine(p,16,14,16,29);
                        g.DrawLine(p,10,6,23,11); g.DrawLine(p,23,11,23,17); break;
                    case "LIVING AREA":
                        g.FillPolygon(b,new[] { new Point(1,15),new Point(16,2),new Point(31,15) });
                        g.DrawLines(p,new[] { new Point(6,14),new Point(6,28),new Point(26,28),new Point(26,14) });
                        g.FillRectangle(b,13,19,6,9); break;
                    case "ACADEMY":
                        p.Width = 1.5f;
                        g.TranslateTransform(16,16); g.FillEllipse(b,-3,-3,6,6);
                        for (int i=0; i<3; i++) { g.DrawEllipse(p,-15,-6,30,12); g.RotateTransform(60); }
                        break;
                    case "MISSIONS":
                        g.DrawRectangle(p,6,6,20,23); g.FillRectangle(b,11,2,10,8);
                        g.DrawLine(p,11,15,21,15); g.DrawLine(p,11,21,18,21); break;
                    case "BUILD":
                        g.FillPolygon(b,new[] { new Point(2,26),new Point(15,13),new Point(15,7),new Point(20,2),
                            new Point(25,2),new Point(20,8),new Point(24,12),new Point(30,7),new Point(30,13),
                            new Point(25,18),new Point(19,18),new Point(7,30) }); break;
                    case "FLEET":
                        g.FillPolygon(b,new[] { new Point(1,21),new Point(31,15),new Point(26,25),new Point(5,27) });
                        g.FillRectangle(b,7,12,16,6); g.FillRectangle(b,11,7,8,6);
                        g.DrawLine(p,15,3,15,9); g.DrawLine(p,21,14,28,11); break;
                    case "mail":
                        g.DrawRectangle(p,2,6,28,20); g.DrawLine(p,2,7,16,17); g.DrawLine(p,16,17,30,7); break;
                    case "calendar":
                        g.DrawRectangle(p,4,7,24,21); g.DrawLine(p,4,13,28,13);
                        g.DrawLine(p,10,4,10,9); g.DrawLine(p,22,4,22,9); g.FillRectangle(b,9,17,6,6); break;
                    case "gear":
                        g.TranslateTransform(16,16); p.Width=5; g.DrawEllipse(p,-9,-9,18,18);
                        for (int i=0; i<8; i++) { g.FillRectangle(b,-2.6f,-14,5.2f,5); g.RotateTransform(45); }
                        break;
                    case "eye":
                        g.DrawBezier(p,1,16,7,1,25,1,31,16); g.DrawBezier(p,1,16,7,31,25,31,31,16);
                        g.FillEllipse(b,11,11,10,10); break;
                    case "camera":
                        g.DrawRectangle(p,3,9,26,19); g.DrawEllipse(p,11,13,10,10); g.FillRectangle(b,10,4,12,5); break;
                    case "rotate":
                        g.DrawLines(p,new[] { new Point(8,6),new Point(2,6),new Point(2,26),new Point(12,26) });
                        g.DrawLines(p,new[] { new Point(20,6),new Point(30,6),new Point(30,26),new Point(24,26) });
                        g.DrawLine(p,10,2,22,30); break;
                    case "refresh":
                        g.DrawArc(p,3,3,26,26,180,140); g.DrawArc(p,3,3,26,26,0,140);
                        g.DrawLines(p,new[] { new Point(26,2),new Point(27,9),new Point(20,10) });
                        g.DrawLines(p,new[] { new Point(6,30),new Point(5,23),new Point(12,22) }); break;
                    case "guide":
                        g.DrawPolygon(p,new[] { new Point(16,1),new Point(20,12),new Point(31,16),
                            new Point(20,20),new Point(16,31),new Point(12,20),new Point(1,16),new Point(12,12) }); break;
                    case "manual":
                        g.DrawLine(p,16,9,16,28);
                        g.DrawPolygon(p,new[] { new Point(2,5),new Point(16,9),new Point(30,5),
                            new Point(30,23),new Point(16,28),new Point(2,23) }); break;
                    case "mute":
                        g.DrawPolygon(p,new[] { new Point(2,13),new Point(8,13),new Point(16,5),
                            new Point(16,27),new Point(8,19),new Point(2,19) });
                        g.DrawArc(p,10,5,18,22,-50,100); g.DrawLine(p,3,2,30,30); break;
                }
            }
            g.Restore(state);
        }

        private static void Commander(Graphics g, string ship, bool oathed)
        {
            Plate(g,44,14,282,42,21,Color.FromArgb(184,16,24,38));
            Plate(g,12,12,67,67,8,Ice,Color.White,2);
            Plate(g,16,16,59,59,6,Color.FromArgb(221,239,255));
            Symbol(g,"DOCK",24,23,43,Color.FromArgb(39,119,191));
            if (oathed) PreviewTheme.DrawRing(g,new Rectangle(56,56,21,21),Color.DarkGoldenrod);
            Label(g,string.IsNullOrEmpty(ship) ? "港区指挥官" : ship,91,17,172,28,18,Color.White,
                "Microsoft YaHei UI", StringAlignment.Near);
            g.FillRectangle(Brushes.SlateGray,96,47,153,2);
            g.FillRectangle(Brushes.LightCyan,96,47,109,2);
            Label(g,"142",259,14,59,28,24,Color.White,"Bahnschrift");
            Label(g,"L E V E L",259,39,59,13,7,Ice,"Arial");
            for (int i=0; i<2; i++)
            {
                int x=11+i*114;
                Color edge = i==0 ? Color.FromArgb(232,136,66) : Color.FromArgb(56,200,240);
                Plate(g,x,110,99,35,18,Glass,edge,1.8f);
                Plate(g,x+5,114,27,27,14,Color.Transparent,edge,1.6f);
                Symbol(g,i==0?"manual":"guide",x+9,118,19,edge);
                Label(g,i==0?"手册":"指引",x+33,110,59,34,18,Ice);
            }
        }

        private static void Resources(Graphics g)
        {
            string[] amounts = { "20313","78852","562" };
            for (int i=0; i<3; i++)
            {
                int x=498+172*i;
                Plate(g,x,23,140,26,4,Color.FromArgb(130,12,21,38));
                if (i<2) Label(g,i==0?"MAX: 17150":"MAX: 105300",x+6,1,111,21,14,Ice,"Bahnschrift");
                Label(g,amounts[i],x+15,21,98,29,22,i==2?Color.FromArgb(255,232,92):Color.White,
                    "Bahnschrift",StringAlignment.Far);
                Plate(g,x+114,24,24,24,3,Glass);
                g.FillRectangle(Brushes.CornflowerBlue,x+118,35,16,2);
                g.FillRectangle(Brushes.CornflowerBlue,x+125,28,2,16);
            }
            var state=g.Save();
            g.TranslateTransform(500,36); g.RotateTransform(-24);
            Plate(g,-10,-14,20,28,3,Ink,Color.Silver);
            for (int y=-10; y<=10; y+=10) g.DrawLine(Pens.Gray,-10,y,10,y);
            g.FillRectangle(Brushes.Silver,-5,-3,10,6);
            g.Restore(state);
            Plate(g,656,21,30,30,15,Color.Goldenrod,Color.LemonChiffon);
            Plate(g,659,24,24,24,12,Color.Gold,Color.DarkOrange,2);
            Symbol(g,"guide",662,27,18,Color.LightYellow);
            g.FillPolygon(Brushes.Crimson,new[] { new Point(830,36),new Point(848,24),new Point(863,28),new Point(852,49) });
            g.FillPolygon(Brushes.DeepPink,new[] { new Point(830,36),new Point(848,24),new Point(854,33) });
            g.DrawLines(Pens.Pink,new[] { new Point(841,29),new Point(852,49),new Point(854,33),new Point(863,28) });
            Plate(g,1010,18,254,37,8,Color.FromArgb(240,246,249,254));
            string[] symbols={"mail","calendar","gear"};
            for (int i=0; i<3; i++)
            {
                if (i>0) g.DrawLine(Pens.LightSteelBlue,1010+i*85,26,1010+i*85,48);
                Symbol(g,symbols[i],1039+85*i,23,27,Ink);
            }
            Diamond(g,1079,23,"2");
            for (int i=0; i<2; i++)
            {
                int x=1068+i*110;
                Banner(g,x,80,84,82,i);
                Plate(g,x-4,164,92,24,12,Glass,Line);
                Label(g,i==0?"限时活动":"活动汇总",x-4,164,92,24,15,Color.White);
            }
            Diamond(g,1150,82,"1");
        }
        // The event thumbnails use the same original compass and horizon motif as the banner.
        private static void Banner(Graphics g, int x, int y, int w, int h, int variant)
        {
            var rect = new Rectangle(x,y,w,h);
            Color start = new[] { Color.Plum, Color.LightSkyBlue, Color.MidnightBlue, Color.LavenderBlush }[variant];
            Color end = new[] { Color.SlateBlue, Color.LightPink, Color.MediumSlateBlue, Color.LightCyan }[variant];
            using (var path = Rounded(rect, variant < 2 ? 13 : 6))
            using (var gradient = new LinearGradientBrush(rect,start,end,30f))
            using (var pen = new Pen(Ice,2))
            using (var light = new SolidBrush(Color.FromArgb(75,Color.White)))
            {
                var state = g.Save();
                g.FillPath(gradient,path);
                g.SetClip(path,CombineMode.Intersect);
                g.TranslateTransform(x+w*(variant<2 ? .5f : .79f),y+h*.5f);
                g.RotateTransform(variant==0 ? 18 : -22);
                for(int i=0;i<5;i++) g.FillRectangle(light,-w,-h+i*24,w*2,8);
                g.FillEllipse(light,-34,-34,68,68);
                g.DrawEllipse(pen,-29,-29,58,58);
                Symbol(g,variant==1 ? "DOCK" : "guide",-22,-22,44,Color.White);
                Symbol(g,"guide",-35,-34,11,Ice);
                Symbol(g,"guide",24,15,16,Ice);
                g.Restore(state);
                g.DrawPath(pen,path);
            }
        }

        private static void LeftRail(Graphics g, int h)
        {
            var state=g.Save();
            g.TranslateTransform(0,h*.33f);
            g.RotateTransform(45);
            Plate(g,-40,-40,80,80,6,Glass,Line,3);
            g.Restore(state);
            using (var p = new Pen(Ice,3))
            {
                int y=(int)(h*.33f);
                g.DrawLine(p,16,y-17,33,y); g.DrawLine(p,33,y,16,y+17);
            }
            Diamond(g,45,h*.33f-23,"N");
            state=g.Save();
            g.TranslateTransform(33,h*.53f); g.RotateTransform(-6);
            Plate(g,-13,-23,26,46,3,Glass,Ice);
            Label(g,"22:55",-13,-22,26,13,8,Ice,"Arial");
            g.FillEllipse(Brushes.LightSteelBlue,-5,-2,10,10);
            g.FillPie(Brushes.LightSteelBlue,-10,7,20,22,180,180);
            g.Restore(state);
            Diamond(g,39,h*.53f-34,"!");
            string[] icons={"eye","camera","rotate","refresh"};
            for(int i=0;i<4;i++)
            {
                int x=20+i*66;
                Plate(g,x,h-235,39,39,20,Color.FromArgb(174,18,26,40));
                Symbol(g,icons[i],x+7,h-228,25,Ice);
            }
            Banner(g,17,h-190,272,100,2);
            Label(g,"SPECIAL EVENT",25,h-174,140,18,12,Ice,"Arial",StringAlignment.Near);
            Label(g,"港区巡礼",23,h-159,146,38,28,Color.White);
            Plate(g,30,h-115,111,3,1,Ice);
            for(int i=0;i<6;i++) Plate(g,193+i*16,h-84,i==0?16:6,5,3,Ice);
        }

        private static void Actions(Graphics g)
        {
            Banner(g,1102,360,162,53,3);
            Label(g,"港区活动",1105,360,140,52,24,Color.FromArgb(98,62,143));
            Diamond(g,1254,360,"!");
            Plate(g,1029,425,68,162,11,Ice);
            Label(g,"编",1031,435,50,32,26,Ink);
            Label(g,"队",1031,465,50,32,26,Ink);
            var state=g.Save();
            g.TranslateTransform(1090,499); g.RotateTransform(90);
            Label(g,"FORMATION",0,0,80,16,10,Ink,"Arial");
            g.Restore(state);

            var rect = new Rectangle(1116,425,148,162);
            using (var path=Rounded(rect,12))
            using (var fill=new LinearGradientBrush(rect,Color.White,Color.Blue,55f))
            using (var p=new Pen(Color.FromArgb(100,Color.White),1.3f))
            {
                fill.InterpolationColors = new ColorBlend {
                    Colors=new[] { Color.FromArgb(124,226,255),Color.FromArgb(44,150,244),Color.FromArgb(22,104,214) },
                    Positions=new[] { 0f,.57f,1f } };
                g.FillPath(fill,path);
                state=g.Save();
                g.SetClip(path,CombineMode.Intersect);
                g.TranslateTransform(1190,489);
                for(int i=0; i<3; i++) g.DrawEllipse(p,-44-i*11,-44-i*11,88+22*i,88+22*i);
                g.DrawLine(p,0,-74,0,79); g.DrawLine(p,-85,0,85,0);
                for(int i=0; i<5; i++)
                {
                    int y=3+i*7;
                    g.DrawLine(p,32,y,82,y-42);
                    g.DrawLine(p,-32,y,-82,y-42);
                }
                Symbol(g,"DOCK",-30,-30,60,Ice);
                g.Restore(state);
                p.Color=Ice; p.Width=2;
                g.DrawPath(p,path);
            }
            Label(g,"出击",1122,522,103,41,32,Color.White);
            Plate(g,1131,561,109,15,2,Glass);
            Label(g,"WEIGH ANCHOR",1131,561,109,15,10,Color.White,"Arial");
            Diamond(g,1254,426,"!");
            Plate(g,967,548,39,39,6,Glass,Line);
            Label(g,"↗",967,548,39,39,24,Ice,"Segoe UI Symbol");
            Plate(g,884,606,380,34,10,Glass);
            Plate(g,900,612,56,22,4,Color.MediumSlateBlue);
            Label(g,"[舰队]",900,612,56,22,13,Color.White);
            Label(g,"指挥官: 港区信号同步中",963,606,249,34,14,Ice,"Microsoft YaHei UI",StringAlignment.Near);
            Symbol(g,"mute",1231,611,24,Line);
        }

        private static void Dock(Graphics g, float w, float h)
        {
            string[] names={"商店","船坞","仓库","生活区","科研","任务","建造","大舰队"};
            string[] english={"SHOP","DOCK","STORAGE","LIVING AREA","ACADEMY","MISSIONS","BUILD","FLEET"};
            float step=(w-24)/8, y=h-65;
            for(int i=0;i<8;i++)
            {
                float x=15+step*i;
                Plate(g,x,y+3,step-6,52,6,Color.FromArgb(95,9,14,28));
                Plate(g,x,y,step-6,52,6,Ice);
                Symbol(g,english[i],x+step*.15f-5,y+11,30,Ink);
                Label(g,names[i],x+step*.37f,y+7,step*.55f,26,15,Ink);
                Label(g,english[i],x+step*.37f,y+31,step*.55f,12,8,Color.SlateGray,"Arial");
                if(i==0 || i==3 || i==4 || i==7) Diamond(g,x+step-19,y+3,"!");
            }
        }

        public static Bitmap Frames(Size size) { return Frames(size, "", false); }

        public static Bitmap Frames(Size size, string shipName, bool oathed)
        {
            var layer=Layer(size.Width,size.Height);
            float s=Scale(size), w=size.Width/s, h=size.Height/s;
            using(var g=Graphics.FromImage(layer))
            {
                g.ScaleTransform(s,s);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                using(var shade=new LinearGradientBrush(new RectangleF(0,0,w,110),Color.FromArgb(162,8,18,43),
                    Color.FromArgb(0,8,18,43),LinearGradientMode.Vertical))
                    g.FillRectangle(shade,0,0,w,109);
                Commander(g,shipName,oathed);
                LeftRail(g,(int)h);
                Dock(g,w,h);
                g.TranslateTransform(w-1280,0);
                Resources(g);
                g.TranslateTransform(0,h-720);
                Actions(g);
            }
            return layer;
        }

        public static Bitmap Caption(Size size, string text) { return Caption(size, text, ""); }

        public static Bitmap Caption(Size size, string text, string speaker)
        {
            float s=Scale(size);
            int width=(int)Math.Ceiling(Math.Min(size.Width-820*s,660*s));
            int pad=(int)Math.Ceiling(24*s), span=Math.Max(1,width-2*pad);
            using(var probe=Layer(1,1))
            using(var g=Graphics.FromImage(probe))
            using(var font=new Font("Microsoft YaHei UI",Math.Max(1,16*s),FontStyle.Regular,GraphicsUnit.Pixel))
            using(var fmt=new StringFormat { LineAlignment=StringAlignment.Center, Trimming=StringTrimming.EllipsisCharacter })
            {
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                int height=(int)Math.Ceiling(Math.Min(size.Height*.65f,
                    Math.Max(96*s,g.MeasureString(text,font,span,fmt).Height+36*s)));
                var bitmap=Layer(width,height);
                using(var canvas=Graphics.FromImage(bitmap))
                using(var ticks=new SolidBrush(Color.FromArgb(105,Color.White)))
                {
                    canvas.SmoothingMode=SmoothingMode.AntiAlias;
                    canvas.TextRenderingHint=g.TextRenderingHint;
                    Plate(canvas,1,1,width-2,height-2,6*s,Color.FromArgb(189,14,22,36),Color.FromArgb(41,Color.White),s);
                    canvas.DrawString(text,font,Brushes.White,new RectangleF(pad,8*s,span,height-16*s),fmt);
                    for(int i=0;i<6;i++) canvas.FillRectangle(ticks,(10+i*6)*s,9*s,4*s,s);
                    int[] bars={2,4,7,3,5,10,6,3,5,2,4,7,4,2};
                    for(int i=0;i<bars.Length;i++)
                        canvas.FillRectangle(ticks,width-(54-i*3)*s,height-(11+bars[i]*.5f)*s,1.5f*s,bars[i]*s);
                }
                return bitmap;
            }
        }
    }

    internal sealed partial class LivePreviewForm
    {
        internal bool StartImmersive;
        private readonly TableLayoutPanel previewLayout;
        private readonly int[] chromeRows = { 0, 1, 3, 4 };
        private readonly float[] oldRows = new float[5];
        private FormWindowState normalState;
        private FormBorderStyle normalStyle;
        private Rectangle normalBounds;
        private Size normalMinimum;
        private bool hadEditor, wasDrawing, switchingDisplay;
        private Action restoreFraming;
        private ContextMenuStrip viewerMenu;
        private FadeWindow fade;
        private bool immersed;
        private ImmersiveTopBar topBar;

        private sealed class ImmersiveTopBar : Form
        {
            private readonly LivePreviewForm preview;
            private readonly Timer slide = new Timer { Interval = 16 };
            private readonly Timer delay = new Timer();
            private readonly Stopwatch clock = new Stopwatch();
            private readonly Rectangle screen;
            private readonly DrawerButton motion = new DrawerButton("动作", icon: "menu");
            private readonly DrawerButton playback = new DrawerButton("暂停");
            private readonly DrawerButton zones = new DrawerButton("触点");
            private readonly DrawerButton harbor = new DrawerButton("港区 HUD (H)");
            private readonly DrawerButton exit = new DrawerButton("退出 (Esc)", danger: true);
            private readonly ContextMenuStrip menu = new ContextMenuStrip { Renderer = new LightMenuRenderer() };
            private float progress, from;
            private bool revealing, introductory = true;

            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams
            {
                get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80 | 0x80000; return p; }
            }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; } // WM_MOUSEACTIVATE, MA_NOACTIVATE
                base.WndProc(ref m);
            }

            internal ImmersiveTopBar(LivePreviewForm view, Form host)
            {
                preview = view;
                screen = Screen.FromControl(host).Bounds;
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = false;
                AutoScaleMode = AutoScaleMode.None;
                DoubleBuffered = true;
                BackColor = PreviewTheme.BarSub;
                Owner = host;
                Opacity = 0;
                int x = 10;
                var widths = new[] { 84, 66, 66, 118, 100 };
                var buttons = new[] { motion, playback, zones, harbor, exit };
                for (int i = 0; i < buttons.Length; i++)
                {
                    DrawerButton b = buttons[i];
                    b.SetBounds(view.Px(x), view.Px(5), view.Px(widths[i]), view.Px(30));
                    b.TabStop = false;
                    b.MouseEnter += PointerChanged;
                    b.MouseLeave += PointerChanged;
                    Controls.Add(b);
                    x += widths[i] + 5;
                }
                ClientSize = new Size(view.Px(x + 5), view.Px(40));
                Left = screen.Left + (screen.Width - Width) / 2;
                Top = screen.Top - view.Px(10);
                using (var path = PreviewTheme.RoundedRect(ClientRectangle, Height / 2)) Region = new Region(path);
                Sync(view.playing, view.surface.ShowZones, view.surface.ShowHarbor);
                PreviewTheme.SmoothFadeMenu(menu, 160);
                menu.Closed += delegate { if (!Disposing && !IsDisposed) { view.surface.Focus(); PointerChanged(this, EventArgs.Empty); } };
                motion.Click += delegate {
                    view.surface.Focus();
                    while (menu.Items.Count > 0) menu.Items[0].Dispose();
                    view.AddMotions(menu.Items);
                    if (menu.Items.Count > 0) menu.Show(motion, new Point(0, motion.Height + view.Px(6)));
                    PointerChanged(this, EventArgs.Empty);
                };
                playback.Click += delegate { view.Toggle(); view.surface.Focus(); };
                zones.Click += delegate { view.ToggleMarks(); view.surface.Focus(); };
                harbor.Click += delegate { view.ToggleHarbor(); view.surface.Focus(); };
                exit.Click += delegate { view.SetImmersive(false); };
                MouseEnter += PointerChanged;
                MouseLeave += PointerChanged;
                view.surface.MouseMove += PointerChanged;
                view.surface.MouseLeave += PointerChanged;
                view.VisibleChanged += PreviewVisibility;
                slide.Tick += delegate {
                    float t = (float)clock.Elapsed.TotalMilliseconds / 160;
                    progress = from + ((revealing ? 1 : 0) - from) * PreviewTheme.EaseOut(t);
                    Top = screen.Top - view.Px(10) + (int)Math.Round(view.Px(22) * progress);
                    Opacity = .96 * progress;
                    if (t >= 1)
                    {
                        slide.Stop();
                        clock.Reset();
                        if (!revealing) Hide();
                    }
                };
                delay.Tick += delegate {
                    delay.Stop();
                    introductory = false;
                    Reveal(OverBar());
                };
                Reveal(true);
                delay.Interval = 2200;
                delay.Start();
            }

            private void PreviewVisibility(object sender, EventArgs e)
            {
                if (preview.Visible) return;
                delay.Stop();
                slide.Stop();
                introductory = revealing = false;
                progress = 0;
                Opacity = 0;
                Hide();
            }

            internal void Sync(bool playing, bool showZones, bool showHarbor)
            {
                playback.Text = playing ? "暂停" : "继续";
                zones.Selected = showZones;
                harbor.Selected = showHarbor;
            }

            private bool OverBar()
            {
                Point p = Cursor.Position;
                return menu.Visible || (Visible && Bounds.Contains(p)) ||
                    (screen.Contains(p) && p.Y <= screen.Top + preview.Px(16));
            }

            // Mouse events wake a hidden bar. No cursor polling while idle.
            private void PointerChanged(object sender, EventArgs e)
            {
                if (Disposing || IsDisposed || !preview.Visible || introductory) return;
                if (OverBar()) { delay.Stop(); Reveal(true); }
                else if (revealing && !delay.Enabled) { delay.Interval = 700; delay.Start(); }
            }

            private void Reveal(bool show)
            {
                if (revealing == show) return;
                revealing = show;
                from = progress;
                if (show && !Visible) Show();
                clock.Restart();
                slide.Start();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                PreviewTheme.Box(e.Graphics, ClientRectangle, Height/2, BackColor, PreviewTheme.AccentBorder, 1);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing && !IsDisposed)
                {
                    preview.surface.MouseMove -= PointerChanged;
                    preview.surface.MouseLeave -= PointerChanged;
                    preview.VisibleChanged -= PreviewVisibility;
                    slide.Dispose();
                    delay.Dispose();
                    menu.Dispose();
                }
                base.Dispose(disposing);
            }
        }

        private void ToggleMarks()
        {
            surface.ShowZones = !surface.ShowZones;
            if (topBar != null) topBar.Sync(playing, surface.ShowZones, surface.ShowHarbor);
            surface.Invalidate();
        }

        private void AddMotions(ToolStripItemCollection items)
        {
            for (int i = 0; i < clips.Items.Count; i++)
            {
                int index = i;
                string label = clips.Items[i].ToString().Replace("&", "&&");
                var choice = new ToolStripMenuItem(label, null, delegate {
                    if (clips.SelectedIndex == index) { Seek(0); Play(true); }
                    else clips.SelectedIndex = index;
                    surface.Focus();
                });
                choice.Checked = clips.SelectedIndex == index;
                items.Add(choice);
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (model == null)
            {
                if (keyData == Keys.Escape) { (ParentForm ?? this).Close(); return true; }
                if (keyData == (Keys.Control | Keys.F) || keyData == Keys.F11 || keyData == Keys.Space ||
                    keyData == Keys.Home || keyData == Keys.H) return true;
            }
            if (keyData == (Keys.Control | Keys.F)) { OpenMotionPicker(); return true; }
            if (MotionPickerOpen)
            {
                if (keyData == Keys.Escape) { CloseMotionPicker(); surface.Focus(); return true; }
                if (keyData != Keys.F11) return base.ProcessCmdKey(ref msg, keyData);
            }
            if (keyData == Keys.F11 || (immersed && keyData == Keys.Escape))
            {
                if (clips.DroppedDown) clips.DroppedDown = false;
                SetImmersive(!immersed);
                return true;
            }
            if (editor.ContainsFocus || clips.DroppedDown) return base.ProcessCmdKey(ref msg, keyData);
            if (keyData == Keys.Space) { Toggle(); return true; }
            if (keyData == Keys.Home) { surface.ResetView(); return true; }
            if (immersed && keyData == Keys.H) { ToggleHarbor(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void ToggleHarbor()
        {
            surface.ShowHarbor = !surface.ShowHarbor;
            surface.RefreshHarbor();
            if (topBar != null) topBar.Sync(playing, surface.ShowZones, surface.ShowHarbor);
        }

        private void ShowViewerMenu(Point where)
        {
            if (model == null || !immersed) return;
            if (viewerMenu != null) viewerMenu.Dispose();
            viewerMenu = new ContextMenuStrip { Font = Font, ShowImageMargin = true };
            viewerMenu.Renderer = new LightMenuRenderer();
            PreviewTheme.SmoothFadeMenu(viewerMenu, 160);
            var exit = new ToolStripMenuItem("退出沉浸模式", null, delegate { SetImmersive(false); });
            exit.ShortcutKeyDisplayString = "Esc";
            viewerMenu.Items.Add(exit);
            viewerMenu.Items.Add(new ToolStripSeparator());
            var motions = new ToolStripMenuItem("切换动作");
            AddMotions(motions.DropDownItems);
            motions.Enabled=clips.Items.Count>0;
            viewerMenu.Items.Add(motions);
            var rates = new ToolStripMenuItem(rateButton.Text);
            AddRateChoices(rates.DropDownItems);
            viewerMenu.Items.Add(rates);
            var quality = new ToolStripMenuItem("画面增强 · " + QualityNames[(int)surface.Quality]);
            AddQualityChoices(quality.DropDownItems);
            viewerMenu.Items.Add(quality);
            foreach (var item in new[] { motions, rates, quality })
            {
                item.DropDown.Renderer = viewerMenu.Renderer;
                PreviewTheme.SmoothFadeMenu(item.DropDown, 160);
            }
            var play = new ToolStripMenuItem(playing ? "暂停" : "继续播放",null,delegate { Toggle(); });
            play.ShortcutKeyDisplayString="Space";
            play.Enabled = duration>0;
            viewerMenu.Items.Add(play);
            viewerMenu.Items.Add("重播",null,delegate { Seek(0); Play(true); }).Enabled=duration>0;
            viewerMenu.Items.Add(new ToolStripSeparator());
            var marks = new ToolStripMenuItem("显示触点", null, delegate { ToggleMarks(); });
            marks.Checked=surface.ShowZones;
            viewerMenu.Items.Add(marks);
            viewerMenu.Items.Add(new ToolStripMenuItem("港区 HUD", null, delegate { ToggleHarbor(); }) {
                Checked = surface.ShowHarbor, ShortcutKeyDisplayString = "H" });
            var fit = new ToolStripMenuItem("适应屏幕",null,delegate { surface.ResetView(); });
            fit.ShortcutKeyDisplayString="Home";
            viewerMenu.Items.Add(fit);
            viewerMenu.Show(surface,where);
        }

        private void SetImmersive(bool enter)
        {
            if (switchingDisplay || immersed == enter || model == null || profile == null) return;
            rateMenu.Close();
            qualityMenu.Close();
            CloseMotionPicker();
            switchingDisplay = true;
            try
            {
                if (fade!=null) { fade.Dispose(); fade=null; }
                if (surface.Capture) surface.Capture=false;
                Form host = ParentForm ?? this;
                if (enter)
                {
                    var screen = Screen.FromControl(host);
                    normalState=host.WindowState;
                    normalStyle=host.FormBorderStyle;
                    normalBounds=normalState==FormWindowState.Normal ? host.Bounds : host.RestoreBounds;
                    normalMinimum=host.MinimumSize;
                    restoreFraming=surface.RememberFraming();
                    hadEditor = drawerOpen;
                    wasDrawing=surface.Editing;
                    tips.Active=false;
                    surface.MenuRequested+=ShowViewerMenu;
                    surface.Immersive=immersed=true;
                    host.WindowState=FormWindowState.Normal;
                    host.MinimumSize=Size.Empty;
                    host.FormBorderStyle=FormBorderStyle.None;
                    host.Bounds=screen.Bounds;
                    host.PerformLayout();
                    previewLayout.PerformLayout();
                    // Only the controls are captured. The OpenGL surface remains live.
                    try
                    {
                        if (Application.MessageLoop && Visible && IsHandleCreated)
                        {
                            fade = new FadeWindow(host, previewLayout, chromeRows, editor.Visible ? editor : (Control)edgeRail, StartImmersive);
                            fade.Show(host);
                        }
                    }
                    catch (Exception)
                    {
                        if (fade!=null) fade.Dispose();
                        fade=null;
                    }
                    StartImmersive=false;
                    SetDrawing(false);
                    surface.SelectedZone=null;
                    surface.ShowZones=false;
                }
                else
                {
                    if (topBar != null) { topBar.Dispose(); topBar = null; }
                    if (viewerMenu != null) viewerMenu.Close();
                    surface.Immersive = immersed = false;
                    surface.RefreshHarbor();
                }
                previewLayout.SuspendLayout();
                try
                {
                    foreach (int row in chromeRows)
                    {
                        var style=previewLayout.RowStyles[row];
                        if (enter) oldRows[row]=style.Height;
                        style.Height=enter ? 0 : oldRows[row];
                        var part = previewLayout.GetControlFromPosition(0,row);
                        if (part != null) part.Visible=!enter;
                    }
                    SetDrawerOpen(!enter && hadEditor, true);
                }
                finally { previewLayout.ResumeLayout(true); }
                if (!enter)
                {
                    surface.MenuRequested-=ShowViewerMenu;
                    host.FormBorderStyle=normalStyle;
                    host.MinimumSize=normalMinimum;
                    host.Bounds=normalBounds;
                    host.WindowState=normalState;
                    host.PerformLayout();
                    surface.ShowZones=outlines.Checked;
                    surface.SelectedZone=hadEditor && editorPage == 0 ? Zone : null;
                    SetDrawing(wasDrawing);
                    tips.Active=true;
                    if (restoreFraming!=null) restoreFraming();
                    restoreFraming=null;
                }
                else surface.ResetView();
                surface.Focus();
                surface.Render();
                if (Application.MessageLoop && Visible && IsHandleCreated)
                {
                    if (enter) topBar = new ImmersiveTopBar(this, host);
                    else
                    {
                        fade = new FadeWindow(host, previewLayout, chromeRows, editor.Visible ? editor : (Control)edgeRail, false, true);
                        fade.Show(host);
                    }
                    surface.Focus();
                }
            }
            finally { switchingDisplay=false; }
        }

        private void DisposeImmersive()
        {
            if (topBar != null) { topBar.Dispose(); topBar = null; }
            if (fade!=null) fade.Dispose();
            if (viewerMenu!=null) viewerMenu.Dispose();
        }
    }

    // A short, non-activating overlay fades away without fading the character,
    // moving the GL context to another window, or taking mouse input.
    internal sealed class FadeWindow : Form
    {
        private readonly Timer tick = new Timer { Interval=16 };
        private readonly Stopwatch time = new Stopwatch();
        private readonly int hold;
        private readonly Bitmap snapshot;
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var p=base.CreateParams;
                p.ExStyle |= 0x08000000 | 0x20 | 0x80 | 0x80000; // NOACTIVATE, TRANSPARENT, TOOLWINDOW, LAYERED
                return p;
            }
        }

        public FadeWindow(Form host,TableLayoutPanel layout,int[] rows,Control editor,bool direct,bool leaving = false)
        {
            FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;
            ShowInTaskbar=false;
            AutoScaleMode=AutoScaleMode.None;
            Opacity=.96;
            if (direct)
            {
                hold=1750;
                int width=(int)(398*host.DeviceDpi/96f),height=(int)(42*host.DeviceDpi/96f);
                Bounds=new Rectangle(host.Left+(host.Width-width)/2,host.Top+host.Height/10,width,height);
                BackColor = PreviewTheme.BarBg;
                using (var path = PreviewTheme.RoundedRect(ClientRectangle, height/2)) Region = new Region(path);
                Paint += delegate(object sender, PaintEventArgs e) {
                    PreviewTheme.Box(e.Graphics, ClientRectangle, height/2, PreviewTheme.BarBg, PreviewTheme.AccentBorder, 1);
                    TextRenderer.DrawText(e.Graphics, "右键切换动作     ·     H 切换港区     ·     Esc 退出沉浸", host.Font,
                        ClientRectangle, PreviewTheme.InkPrimary, PreviewTheme.LabelFlags | TextFormatFlags.HorizontalCenter);
                };
            }
            else
            {
                Bounds = layout.RectangleToScreen(layout.ClientRectangle);
                BackColor = PreviewTheme.StageLight;
                if (!leaving) snapshot = new Bitmap(Width, Height);
                var mask=new Region();
                mask.MakeEmpty();
                foreach (int row in rows) CaptureStrip(layout.GetControlFromPosition(0,row),mask);
                if (editor.Visible) CaptureStrip(editor,mask);
                Region=mask;
                BackgroundImageLayout=ImageLayout.None;
                BackgroundImage=snapshot;
            }
            tick.Tick+=delegate {
                double phase=(time.Elapsed.TotalMilliseconds-hold)/180;
                if (phase>=1) { Dispose(); return; }
                if (phase>=0) Opacity=.96*(1-phase*phase*(3-2*phase));
            };
            Shown+=delegate { time.Restart();tick.Start(); };
        }

        private void CaptureStrip(Control part,Region mask)
        {
            if (part==null || !part.Visible || part.Width==0 || part.Height==0) return;
            Point origin=part.PointToScreen(Point.Empty);
            Rectangle rect=new Rectangle(origin.X-Left,origin.Y-Top,part.Width,part.Height);
            if (rect.X<0 || rect.Y<0 || rect.Right>Width || rect.Bottom>Height) return;
            if (snapshot != null) part.DrawToBitmap(snapshot,rect);
            mask.Union(rect);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                tick.Dispose();
                BackgroundImage=null;
                if (snapshot!=null) snapshot.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
