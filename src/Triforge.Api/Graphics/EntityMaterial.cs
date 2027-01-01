using System;

namespace Triforge.Api;

/// <summary>Masked, non-destructive pixel effects for native and custom actor artwork.</summary>
public enum EntityPixelEffect { None, Pulse, Spectral, Silhouette }

/// <summary>Applies to the final actor pictures, not to the shared game palette or surrounding scene.
/// Engine colors remain SNES BGR555; opacity also retains the per-pixel alpha of imported images.</summary>
public sealed record EntityMaterial
{
    public int Opacity { get; init; } = 100;
    public int Hue { get; init; }
    public int Saturation { get; init; }
    public int Contrast { get; init; }
    public int Brightness { get; init; }
    public EntityPixelEffect Effect { get; init; }
    public int Strength { get; init; } = 50;
    public string Shader { get; init; } = "";
    public EntityMaterial Clean() => this with
    {
        Opacity=Math.Clamp(Opacity,0,100), Hue=Math.Clamp(Hue,-360,360),
        Saturation=Math.Clamp(Saturation,-100,100), Contrast=Math.Clamp(Contrast,-100,100),
        Brightness=Math.Clamp(Brightness,-100,100), Strength=Math.Clamp(Strength,0,100),
        Effect=Enum.IsDefined(Effect)?Effect:EntityPixelEffect.None, Shader=EntityShader.Problem(Shader)==null?Shader??"":""
    };
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsNeutral => Opacity==100 && Hue%360==0 && Saturation==0 && Contrast==0 && Brightness==0 &&
        (Effect==EntityPixelEffect.None || Strength==0) && string.IsNullOrWhiteSpace(Shader);
    internal int Phase(int tick) => (Effect==EntityPixelEffect.Pulse && Strength>0)||!string.IsNullOrWhiteSpace(Shader)
        ? ((tick%64+64)%64)/4 : 0;
    internal uint Color(uint rgba,int phase)
    {
        if(rgba>>24==0)return rgba;
        int c=Colors.ShiftSnes(Colors.ToSnes(rgba),Hue,Saturation,Contrast,Brightness);
        static int Wide(int v)=>v<<3|v>>2;
        int r=Wide(c&31),g=Wide(c>>5&31),b=Wide(c>>10&31);
        double amount=Strength/100.0;
        if(Effect==EntityPixelEffect.Pulse)
            amount*=0.5+0.5*Math.Sin(phase*Math.PI/8);
        int luminance=(r*54+g*183+b*19)/256;
        (int R,int G,int B) target=Effect switch
        {
            EntityPixelEffect.Pulse=>(255,255,255),
            EntityPixelEffect.Spectral=>(luminance/3,Math.Min(255,70+luminance),Math.Min(255,100+luminance)),
            EntityPixelEffect.Silhouette=>(255,255,255),
            _=>(r,g,b)
        };
        int Mix(int a,int v)=>(int)Math.Round(Math.Clamp(a+(v-a)*amount,0,255));
        uint result=(rgba&0xff000000u)|(uint)Mix(r,target.R)|(uint)Mix(g,target.G)<<8|(uint)Mix(b,target.B)<<16;
        return string.IsNullOrWhiteSpace(Shader)?result:EntityShader.Apply(Shader,result,phase);
    }
    /// <summary>Editor preview of the same material, retaining every source pixel's alpha.</summary>
    public uint Preview(uint rgba,int tick=0)
    {
        var m=Clean(); uint color=m.Color(rgba,m.Phase(tick));
        return (color&0xffffffu)|(uint)Math.Round((rgba>>24)*m.Opacity/100.0)<<24;
    }
    public uint[] PreviewPixels(uint[] pixels,int tick=0)
    {
        var m=Clean();int phase=m.Phase(tick);
        return Array.ConvertAll(pixels,c=>(m.Color(c,phase)&0xffffffu)|(uint)Math.Round((c>>24)*m.Opacity/100.0)<<24);
    }
}
