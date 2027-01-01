using Avalonia;
using Triforge.Editor.Engine;

namespace Triforge.Editor.Views;

public sealed partial class MainWindow
{
    // Shared deterministic island silhouette for the native field and expanded world generators.
    internal sealed record OceanRegion(double[,] Heights,PixelPoint Hub,int IslandCount);
    internal static OceanRegion OceanIslands(int width,int height,int seed,int density,int size,int spacing,int sea,int roughness,PixelPoint? fixedHub=null)
    {
        var rng=new Random(seed);
        var z=new double[height,width];
        for(int y=0;y<height;y++)for(int x=0;x<width;x++)z[y,x]=-.35;
        var islands=new List<(double X,double Y,double Rx,double Ry,double Phase)>();
        double extent=Math.Min(width,height),scale=Math.Sqrt(extent/32d);
        double radius=Math.Clamp((4.0+size*.075)*scale*(1.13-sea*.0045),3.5,extent*.23);
        double gap=Math.Clamp(spacing,0,100)*.08;
        void Island(double x,double y,double r)
        {
            double rx=r*(.83+rng.NextDouble()*.34),ry=r*(.76+rng.NextDouble()*.40);
            islands.Add((x,y,rx,ry,rng.NextDouble()*Math.PI*2));
        }
        int margin=Math.Min((int)Math.Ceiling(radius+4),Math.Min(width,height)/3);
        int cx=fixedHub?.X??rng.Next(margin,Math.Max(margin+1,width-margin));
        int cy=fixedHub?.Y??rng.Next(margin,Math.Max(margin+1,height-margin));
        cx=Math.Clamp(cx,Math.Min(3,width/2),Math.Max(width-4,width/2));cy=Math.Clamp(cy,Math.Min(3,height/2),Math.Max(height-4,height/2));
        Island(cx,cy,Math.Max(radius,5));
        int desired=1+(int)Math.Round(width*height/1024d*density/100d*0.8);
        for(int n=0;n<desired*80 && islands.Count<desired;n++)
        {
            double r=radius*(.45+rng.NextDouble()*.55),m=r+3;
            if(width<2*m||height<2*m)break;
            double x=m+rng.NextDouble()*(width-2*m),y=m+rng.NextDouble()*(height-2*m);
            if(islands.Any(v=>Math.Sqrt((x-v.X)*(x-v.X)+(y-v.Y)*(y-v.Y))<Math.Max(v.Rx,v.Ry)+r+gap))continue;
            Island(x,y,r);
        }
        foreach(var (x,y,rx,ry,phase) in islands)
        {
            int reach=(int)Math.Ceiling(Math.Max(rx,ry)*(1.45+roughness*.006));
            for(int py=Math.Max(0,(int)y-reach);py<Math.Min(height,(int)y+reach+1);py++)
            for(int px=Math.Max(0,(int)x-reach);px<Math.Min(width,(int)x+reach+1);px++)
            {
                double dx=(px-x)/rx,dy=(py-y)/ry,angle=Math.Atan2(dy,dx);
                double distortion=(Math.Sin(angle*3+phase)*.12+Math.Sin(angle*7-phase)*.08)*roughness/100d;
                double d=1+distortion-Math.Sqrt(dx*dx+dy*dy);
                z[py,px]=Math.Max(z[py,px],d*.45);
            }
        }
        // The landing has a genuinely dry clearing even at minimum island size.
        for(int y=Math.Max(0,cy-2);y<=Math.Min(height-1,cy+2);y++)
        for(int x=Math.Max(0,cx-2);x<=Math.Min(width-1,cx+2);x++)z[y,x]=Math.Max(z[y,x],.18);
        // Keep an uninterrupted ocean lane across every regional seam.
        for(int y=0;y<height;y++)for(int x=0;x<width;x++)if(x==0||x==width-1||y==0||y==height-1)z[y,x]=-.35;
        return new(z,new(cx,cy),islands.Count);
    }

    internal sealed partial class ShapeWindow
    {
        private Continent PlanOpenOcean(Continent a,int sea,WorldGeography style,Continent echo)
        {
            for(int n=0;n<a.Hubs.Length;n++)
            {
                var origin=a.Origin(n);int width=a.Wide(n),height=a.Tall(n);
                var island=OceanIslands(width,height,unchecked(a.LayoutSeed+n*7613),style.IslandDensity,style.IslandSize,style.IslandSpacing,sea,style.Coast);
                var hub=echo?.Hubs[n]??new PixelPoint(origin.X+island.Hub.X,origin.Y+island.Hub.Y);
                a.Hubs[n]=hub;
                for(int y=0;y<height;y++)for(int x=0;x<width;x++)
                {
                    var p=new PixelPoint(origin.X+x,origin.Y+y);
                    double depth=echo==null?island.Heights[y,x]:echo.HeightMap[p.Y,p.X];
                    a.HeightMap[p.Y,p.X]=depth;
                    if(depth<=0)a.Water.Add(p);
                    double climate=Region(p.X/19d,p.Y/19d,8814);
                    a.Soil[p.Y,p.X]=a.Dark ? (depth<.09?13:climate<.45?14:10) : depth<.075?Sand:climate<.24?Dunes:climate>.65?Woods:Glade;
                    if(Math.Abs(p.X-hub.X)<=2&&Math.Abs(p.Y-hub.Y)<=2)a.Reserve.Add(p);
                    // No routes or raised causeways through the sea. The islands stay genuinely separate.
                }
            }
            return a;
        }
    }
}
