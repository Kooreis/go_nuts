using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace GoNuts.Branch {
    internal static class Art {
        private static readonly Dictionary<string,SolidColorBrush> colors=new Dictionary<string,SolidColorBrush>();
        private static readonly Dictionary<string,Geometry> shapes=new Dictionary<string,Geometry>();
        private static readonly Typeface title=new Typeface(new FontFamily("Georgia"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal);
        private static readonly Typeface label=new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
        internal static readonly string[] Maps={"Sunrise Isle","Bodden Park","Pine Island","Open Grove"};
        internal const string Cream="#FFF1CC", Light="#E5D9B0", Ink="#242E2A", Honey="#F6BC60", Shadow="#293333", Grass="#72AA83";
        private static readonly string[][] coats=new string[][] {
            new[]{"#A4512C","#D17A41","#F4AD68","#683A30"},new[]{"#786254","#A38E78","#D5BD99","#514844"},
            new[]{"#B67B3E","#D6A458","#F9CD82","#7F542F"},new[]{"#544942","#79685A","#AB9B87","#393C3B"},
            new[]{"#884F3E","#BA7961","#E1A78A","#633F37"},new[]{"#A19C8F","#C4BCA6","#E4DCC0","#777B73"},
            new[]{"#67492F","#94663C","#C59A62","#463A30"},new[]{"#A76D4D","#CB9271","#E7B590","#745044"}
        };
        internal static SolidColorBrush B(string hex) {SolidColorBrush b; if(!colors.TryGetValue(hex,out b)){b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); colors[hex]=b;} return b;}
        internal static Pen P(string color,double width) {var p=new Pen(B(color),width);p.Freeze();return p;}
        internal static void Shape(DrawingContext d,string data,string color) {Geometry g;if(!shapes.TryGetValue(data,out g)){g=Geometry.Parse(data);g.Freeze();shapes[data]=g;} d.DrawGeometry(B(color),null,g);}
        internal static void Poly(DrawingContext d,string color,params double[] a) {
            var g=new StreamGeometry();using(var c=g.Open()){c.BeginFigure(new Point(a[0],a[1]),true,true); for(int i=2;i<a.Length;i+=2)c.LineTo(new Point(a[i],a[i+1]),true,false);}g.Freeze(); d.DrawGeometry(B(color),null,g);
        }
        internal static void Line(DrawingContext d,string color,double w,double x,double y,double xx,double yy){d.DrawLine(P(color,w),new Point(x,y),new Point(xx,yy));}
        internal static void Txt(DrawingContext d,string text,double x,double y,double size,string color,bool heading=false,double max=0,bool center=false){
            if(String.IsNullOrEmpty(text))return;
            var f=new FormattedText(text,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,heading?title:label,size,B(color),1.0);
            if(max>0){f.MaxTextWidth=max;f.MaxLineCount=1;f.Trimming=TextTrimming.CharacterEllipsis;}
            if(center) {f.TextAlignment=TextAlignment.Center; x-=max>0?max/2:0; }
            d.DrawText(f,new Point(x,y));
        }
        internal static void Rope(DrawingContext d,double x,double top,double bottom) {
            Line(d,"#4A4036",6,x,top,x,bottom); Line(d,"#B99060",2,x-1,top,x-1,bottom);
            for(double y=top+4;y<bottom;y+=10) Line(d,"#6F5840",2,x-2,y+1,x+2,y-1);
        }
        internal static void Board(DrawingContext d,Rect r,bool selected=false,bool dark=false) {
            double x=r.X,y=r.Y,w=r.Width,h=r.Height;
            string face=selected?"#A75F32":dark?"#48463A":"#745139", lip=selected?"#F9C67E":dark?"#88836A":"#B58B58";
            Poly(d,"#332E28",x+6,y+7,x+w-4,y+5,x+w+2,y+h-2,x+w-5,y+h+5,x+7,y+h+6,x-1,y+h-3);
            Poly(d,face,x+5,y,x+w-7,y+1,x+w,y+6,x+w-2,y+h*.42,x+w-7,y+h*.45,x+w-2,y+h*.50,x+w-3,y+h-3,x+w-8,y+h,x+3,y+h-2,x,y+h*.72,x+3,y+h*.68,x,y+7);
            Line(d,lip,2,x+8,y+3,x+w-10,y+4);
            Line(d,dark?"#3E3E35":"#604532",1.3,x+9,y+h-7,x+w-14,y+h-6);
            if(w>75) {
                double xx=x+w-13, yy=y+h*.68;
                d.DrawEllipse(null,P(dark?"#575749":"#856144",1),new Point(xx-10,yy),7.5,1.8);
                double gy=y+h*.28;
                Line(d,dark?"#514F40":"#926844",1,x+13,gy,x+Math.Min(w*.33,62),gy-1);
                Line(d,dark?"#555242":"#946B47",1,x+w-Math.Min(w*.34,108),y+h*.76,x+w-20,y+h*.76+1);
                d.DrawEllipse(B("#423D32"),null,new Point(x+9,y+9),1.6,1.6);
                d.DrawEllipse(B("#423D32"),null,new Point(x+w-10,y+9),1.6,1.6);
            }
            if(selected){Line(d,"#F7CB85",2,x+9,y+h-3,x+w-10,y+h-3);}
        }
        internal static void Pine(DrawingContext d,double x,double y,double h,string dark,string lit) {
            d.PushTransform(new TranslateTransform(x,y));d.PushTransform(new ScaleTransform(h/100,h/100));
            Shape(d,"M -3,0 L -1,-77 2,-78 4,1 Z",dark);
            Shape(d,"M 0,-100 L -12,-75 -8,-76 -20,-55 -14,-57 -29,-32 -19,-36 -35,-12 -5,-21 0,-17 37,-13 22,-37 29,-34 14,-58 21,-54 9,-76 13,-74 Z",dark);
            Shape(d,"M 0,-100 L 4,-75 1,-76 12,-54 6,-57 18,-32 11,-34 26,-15 37,-13 22,-37 29,-34 14,-58 21,-54 9,-76 13,-74 Z",lit);
            d.Pop();d.Pop();
        }
        internal static DrawingImage Background() {
            var g=new DrawingGroup();using(var d=g.Open()){
                d.PushClip(new RectangleGeometry(new Rect(0,0,1280,720)));
                var sky=new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#658B99"),(Color)ColorConverter.ConvertFromString("#EDD1A6"),90);sky.Freeze();
                d.DrawRectangle(sky,null,new Rect(0,0,1280,720));
                d.DrawEllipse(B("#F3D9A4"),null,new Point(937,156),56,56);
                Shape(d,"M 641,128 L 701,122 757,123 790,120 854,125 882,132 772,132 721,135 Z","#CAD4C2");
                Shape(d,"M 847,200 L 914,193 953,193 987,189 1042,194 1088,202 1004,203 949,207 Z","#EAD9B9");
                Shape(d,"M 0,300 L 95,255 198,272 289,221 351,238 459,183 498,174 549,215 598,208 679,280 757,225 814,214 860,186 900,211 928,230 994,218 1052,188 1104,200 1168,156 1279,222 1280,520 0,520 Z","#A4B9AD");
                Shape(d,"M 287,224 L 344,243 460,184 499,175 458,213 433,226 401,229 391,249 342,262 Z M 721,263 L 813,214 859,186 876,199 850,198 816,224 800,222 767,250 Z M 1020,212 L 1051,188 1103,200 1168,156 1192,172 1170,165 1101,214 1058,205 Z","#D0D2B8");
                Shape(d,"M 0,324 L 121,252 205,297 270,277 386,328 534,258 571,246 628,275 716,321 811,282 887,302 977,268 1059,291 1168,228 1280,248 1280,530 0,530 Z","#809C94");
                Shape(d,"M 534,258 L 572,246 628,275 715,321 685,319 610,283 575,256 Z M 1030,305 L 1168,228 1210,236 1160,237 1124,264 1106,266 Z","#B3BA9E");
                var rng=new Random(914);
                for(int layer=0;layer<3;layer++){
                    for(double x=-40;x<1340;x+=10+layer*8+rng.Next(10)){
                        double y=390+layer*74+Math.Sin(x*.008+layer*2)*22+Math.Cos(x*.016)*13;
                        double h=22+layer*10+rng.Next(34+15*layer);
                        Pine(d,x,y,h,new[]{"#78948A","#597D74","#466D62"}[layer],new[]{"#89A295","#749083","#607F69"}[layer]);
                    }
                    var points=new List<double>();
                    for(double x=-20;x<=1320;x+=20){points.Add(x);points.Add(378+layer*74+Math.Sin(x*.008+layer*2)*22+Math.Cos(x*.016)*13);}
                    points.Add(1320);points.Add(720);points.Add(-20);points.Add(720);
                    Poly(d,new[]{"#78948A","#5B7C72","#486A5E"}[layer],points.ToArray());
                }
                Shape(d,"M 0,540 Q 180,498 385,535 T 763,525 Q 925,494 1097,551 T 1280,530 L 1280,720 0,720 Z","#3B594D");
                for(int i=0;i<42;i++){
                    double x=rng.Next(1340)-35;
                    Pine(d,x,700+rng.Next(60),100+rng.Next(100),"#354F43","#476350");
                }
                // Silhouetted needles frame the clearing without covering the branch.
                Pine(d,1248,622,337,"#3C594B","#55715C"); Pine(d,1313,588,342,"#304C42","#415E4D");
                Shape(d,"M 0,647 Q 282,603 428,669 T 800,654 Q 1071,598 1280,653 L 1280,720 0,720 Z","#2E493F");
                d.Pop();
            }g.Freeze();var image=new DrawingImage(g);image.Freeze();return image;
        }
        internal static double BranchY(double x){return 410-.000055*(x-590)*(x-590)+14*Math.Sin(x/640);}
        internal static void Bough(DrawingContext d){
            Shape(d,"M -90,-70 L 86,-70 104,22 90,126 103,192 93,262 121,324 170,364 263,394 429,418 599,423 739,416 931,393 1071,375 1167,361 1249,354 1205,377 1106,406 971,438 776,458 612,475 437,489 298,493 183,482 139,496 107,579 92,719 -48,766 Z","#433C32");
            Shape(d,"M -33,-46 L 56,-34 67,88 45,154 66,226 62,291 102,351 161,385 296,423 463,443 608,446 820,427 1070,382 1204,358 1167,373 1010,408 820,448 615,471 429,483 317,482 176,455 130,447 89,480 59,588 55,709 -16,719 Z","#715236");
            Shape(d,"M 48,-22 L 85,-15 94,41 79,152 96,202 85,267 108,319 165,361 284,394 417,410 608,418 790,403 956,385 1120,358 1236,349 1207,362 1109,381 959,403 792,422 618,435 453,434 266,412 138,379 88,335 73,286 73,220 58,161 69,86 Z","#AE8456");
            Shape(d,"M 77,305 Q 106,341 158,358 L 280,391 421,409 596,414 724,409 936,382 1106,356 1244,347 1223,354 1158,367 1086,375 1040,382 1020,379 960,392 866,404 846,400 714,419 578,425 454,419 442,416 372,412 295,401 240,390 198,384 117,350 Z","#E8D9AE");
            Shape(d,"M 142,467 Q 218,449 308,460 T 488,469 Q 313,488 187,472 L 100,513 Z M 327,435 Q 480,464 625,447 Q 491,471 327,435 Z M 28,51 L 50,142 45,201 34,265 37,303 20,258 26,179 Z","#59442E");
            Shape(d,"M 639,449 L 771,432 881,420 786,439 681,456 Z M 978,409 L 1070,387 1138,376 1100,389 Z","#93754B");
            Shape(d,"M 833,399 L 855,372 869,341 881,330 874,348 868,368 892,354 898,342 906,336 903,351 889,365 865,380 855,400 Z","#745638");
            Shape(d,"M 1160,362 L 1196,342 1216,318 1233,307 1221,325 1210,344 1239,335 1261,309 1270,307 1253,337 1232,349 1204,358 Z","#8F7148");
            Shape(d,"M -10,116 L 77,87 126,48 152,0 171,-9 157,47 139,78 123,91 103,108 44,139 Z","#604731");
            for(int i=0;i<23;i++){double x=159+i*43;double y=BranchY(x)+18+Math.Sin(i*9)*8;Line(d,"#90714B",1.5,x,y,x+12+i%16,y+1);}
            for(int i=0;i<13;i++){double x=74+i*8;double y=25+i%3*7;Poly(d,i%2==0?"#728051":"#A49A63",x,y,x+11,y-9,x+18,y-9,x+10,y-1);}
        }
        internal static void SquirrelBody(DrawingContext d,double x,double y,double scale,int skin,double gait,bool rear=false){
            string[] c=coats[Math.Abs(skin)%coats.Length];
            d.PushTransform(new TranslateTransform(x,y));d.PushTransform(new ScaleTransform(scale,scale));
            if(rear) {
                Shape(d,"M -30,0 Q -36,-22 -19,-36 Q -33,-73 -25,-78 Q -17,-80 -10,-56 Q 0,-63 11,-55 Q 18,-81 25,-78 Q 31,-73 22,-38 Q 37,-24 32,0 Z",c[3]);
                Shape(d,"M -26,0 L -26,-21 -15,-34 -23,-67 -12,-51 0,-57 13,-51 24,-67 17,-34 28,-21 27,0 Z",c[1]);
                Shape(d,"M -25,-22 L -12,-42 -3,-53 10,-51 2,-41 -3,-20 -7,0 -25,0 Z",c[2]);
                Shape(d,"M 8,-37 L 20,-41 24,-31 30,-20 29,0 11,0 16,-17 Z",c[0]);
            } else {
                double sway=Math.Sin(gait)*3;
                d.PushTransform(new RotateTransform(sway,-8,-19));
                Shape(d,"M -8,-8 Q -39,-1 -51,-18 Q -59,-30 -56,-49 Q -57,-73 -38,-87 Q -22,-99 -13,-85 Q -5,-72 -15,-58 Q -22,-49 -28,-40 Q -32,-30 -20,-27 L -5,-31 Z",c[3]);
                Shape(d,"M -13,-12 Q -41,-7 -49,-21 Q -60,-43 -46,-70 Q -37,-90 -24,-91 Q -10,-92 -11,-78 Q -12,-62 -27,-51 Q -42,-35 -26,-27 L -6,-29 Z",c[1]);
                Shape(d,"M -52,-47 Q -48,-72 -34,-83 Q -19,-96 -13,-83 Q -15,-79 -26,-76 Q -42,-67 -52,-47 Z",c[2]);
                Shape(d,"M -45,-21 Q -38,-8 -14,-14 L -6,-25 -22,-23 -35,-29 Z",c[0]);d.Pop();
                double bounce=Math.Abs(Math.Sin(gait))*2;
                d.PushTransform(new TranslateTransform(0,-bounce));
                Shape(d,"M -14,-2 Q -30,-3 -27,-22 Q -23,-39 -10,-41 Q -2,-50 5,-47 Q 11,-53 20,-46 Q 36,-41 40,-32 L 34,-27 22,-25 Q 14,-22 11,-14 L 17,-7 27,-5 25,-2 11,-2 4,-6 -2,-4 -1,-1 Z",c[3]);
                Shape(d,"M -23,-10 Q -27,-25 -18,-32 Q -7,-43 3,-40 Q 7,-45 15,-44 L 27,-38 36,-32 29,-29 18,-28 Q 13,-23 9,-15 L 0,-7 -15,-5 Z",c[1]);
                Shape(d,"M 3,-39 Q 12,-47 21,-39 L 32,-32 22,-31 17,-27 11,-17 5,-12 3,-21 Z",c[2]);
                Shape(d,"M 3,-41 L 0,-59 4,-63 13,-46 Z M 13,-45 L 14,-60 17,-64 21,-46 Z",c[3]);
                Shape(d,"M 4,-58 L 7,-46 10,-46 Z M 17,-57 L 17,-47 20,-47 Z",c[2]);
                d.DrawEllipse(B("#282A26"),null,new Point(23,-37),2.6,2.7);d.DrawEllipse(B("#FFF2CC"),null,new Point(23.8,-37.8),.8,.8);
                Poly(d,"#3C352E",36,-33,40,-32,38,-29,35,-30);
                Poly(d,c[0],-20,-18,-7,-23,0,-16,-3,-9,-14,-6,-21,-9);
                d.Pop();
                double step=Math.Sin(gait)*4;
                Poly(d,c[3],-18,-6,-7,-6,-6+step,-2,2+step,-2,3+step,1,-19,1);
                Poly(d,c[0],4,-12,11,-10,13-step,-5,20-step,-4,21-step,-1,9,-1);
            }
            d.Pop();d.Pop();
        }
        internal static void Portrait(DrawingContext d,double x,double y,double size,int skin) {
            string[] c=coats[Math.Abs(skin)%coats.Length];d.PushTransform(new TranslateTransform(x,y));d.PushTransform(new ScaleTransform(size,size));
            Shape(d,"M -28,-19 L -34,-51 -28,-58 -12,-34 -4,-36 9,-35 22,-55 28,-57 29,-20 34,-8 27,10 10,26 -2,29 -20,19 -33,5 -35,-6 Z",c[3]);
            Shape(d,"M -27,-22 L -29,-48 -15,-29 -3,-32 10,-30 25,-49 24,-21 29,-6 24,6 7,21 -5,24 -23,13 -30,3 -32,-8 Z",c[1]);
            Shape(d,"M -25,-37 L -19,-27 -24,-24 Z M 22,-39 L 21,-26 17,-28 Z",c[2]);
            Shape(d,"M -29,-7 L -21,-5 -15,4 -4,6 2,1 11,1 21,-10 29,-9 22,6 6,23 -4,25 -22,13 Z",c[2]);
            Shape(d,"M -4,-29 L 6,-27 11,-17 3,-6 -5,-6 -9,-15 Z",c[0]);
            d.DrawEllipse(B("#222C27"),null,new Point(-16,-10),3.3,4.5);d.DrawEllipse(B("#222C27"),null,new Point(14,-12),3.3,4.5);
            d.DrawEllipse(B(Cream),null,new Point(-15,-12),1.2,1.3);d.DrawEllipse(B(Cream),null,new Point(15,-14),1.2,1.3);
            Poly(d,"#45322C",-5,2,4,1,7,3,1,8,-4,6);
            Line(d,c[3],1.2,1,7,0,12);Line(d,c[3],1.2,0,12,-5,14);Line(d,c[3],1.2,0,12,5,13);
            d.Pop();d.Pop();
        }
        internal static void MapArt(DrawingContext d,Rect r,int map){
            d.PushClip(new RectangleGeometry(r));d.PushTransform(new TranslateTransform(r.X,r.Y));d.PushTransform(new ScaleTransform(r.Width/180,r.Height/84));
            string[] sky={"#E5CFA1","#BAC4A6","#ACBDB6","#ADB8C1"};
            d.DrawRectangle(B(sky[map]),null,new Rect(0,0,180,84));
            d.DrawEllipse(B(map==3?"#EBE1C4":"#F8E4AD"),null,new Point(132,21),10,10);
            Shape(d,"M 0,56 L 16,38 39,48 67,24 80,30 94,48 111,40 133,53 160,34 180,41 180,84 0,84 Z",map==3?"#819698":"#8F9F89");
            Shape(d,"M 60,30 L 67,24 80,30 87,38 73,32 65,34 Z","#EAE2C0");
            if(map==0){Shape(d,"M 0,53 Q 27,45 58,58 T 115,61 Q 143,50 180,51 L 180,84 0,84 Z","#547C70");
                Shape(d,"M 0,71 Q 48,57 100,67 T 180,62 L 180,84 0,84 Z","#CCAD74");Pine(d,23,68,48,"#466451","#658064");
                Shape(d,"M 106,60 L 111,65 131,64 139,59 127,60 Z","#755439");
            }else if(map==1){Shape(d,"M 0,65 Q 45,41 94,57 T 180,53 L 180,84 0,84 Z","#789064");
                Shape(d,"M 47,84 Q 49,73 87,64 Q 106,58 88,53 Q 119,59 98,66 Q 79,74 73,84 Z","#D2B781");
                for(int i=0;i<6;i++)Pine(d,i*32,66+(i%2)*9,30+i%3*11,"#536E50","#6E855D");
            }else if(map==2){d.DrawRectangle(B("#70999C"),null,new Rect(0,57,180,27));
                Shape(d,"M 27,67 Q 73,38 118,56 L 155,69 127,73 68,69 Z","#698267");
                for(int i=0;i<8;i++)Pine(d,46+i*11,65+Math.Sin(i)*4,29+i%3*10,"#425D55","#648072");
                Line(d,"#B2C7B5",1,12,76,62,76);
            }else{Shape(d,"M 0,65 Q 42,55 90,61 T 180,53 L 180,84 0,84 Z","#B0AA77");
                Shape(d,"M 0,76 Q 44,60 93,68 T 180,66 L 180,84 0,84 Z","#83946C");
                for(int i=0;i<3;i++)Pine(d,29+i*58,66+i*3,29+i*5,"#566C56","#768972");
            }
            d.Pop();d.Pop();d.Pop();
        }
    }
}
