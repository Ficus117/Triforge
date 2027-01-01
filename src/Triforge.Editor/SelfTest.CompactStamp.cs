using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Triforge.Editor.Controls;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;

namespace Triforge.Editor;
internal static partial class SelfTest
{
    private static void CompactStampTest(MainWindow w,string folder,Action<string> log)
    {
        int checks=0;
        void Check(bool good,string label){log($"{(good?"PASS":"FAIL")} compact Stamp: {label}");if(!good)throw new InvalidOperationException(label);checks++;}
        void Settle(){Pump(Task.Delay(150));w.UpdateLayout();Pump(Task.Delay(80));}
        void Resize(int width,int height){w.Width=width;w.Height=height;Settle();}
        T Named<T>(string n) where T:Control=>w.GetVisualDescendants().OfType<T>().First(x=>x.Name==n);
        ScrollViewer Map()=>w.MapGrid.GetVisualAncestors().OfType<ScrollViewer>().First();
        void Verify(string label,bool bottom)
        {
            var dock=w.GetVisualDescendants().OfType<Border>().FirstOrDefault(x=>x.Name=="StampBottomDock");
            var search=w.GetVisualDescendants().OfType<TextBox>().First(x=>x.Watermark?.ToString()?.Contains("Find tiles")==true);
            var palette=w.GetVisualDescendants().OfType<PixelGrid>().FirstOrDefault(x=>x!=w.MapGrid&&x.IsEffectivelyVisible&&x.Bounds.Width>0);
            var map=Map();
            Snap(w,Path.Combine(folder,label+".png"));
            log($"layout window {w.Bounds.Width}x{w.Bounds.Height}, scale {UiSize.Percent}, map {map.Viewport}");
            Check((dock?.IsEffectivelyVisible==true)==bottom, label+" correct palette dock");
            Check(search.IsEffectivelyVisible&&search.Bounds.Width>80&&palette!=null,label+" search and native palette visible");
            Check(map.Viewport.Width>=300&&map.Viewport.Height>=205,label+$" map viewport {map.Viewport.Width:0} x {map.Viewport.Height:0}");
            Snap(w,Path.Combine(folder,label+".png"));
        }
        Pump(w.Open(Find(w.Maps,MapKind.Area,0x2c)));w.SetLayer(EditLayer.Lower);w.SetTool(PaintTool.Pencil);Settle();
        Resize(1400,860);Verify("desktop-auto",true);
        Resize(900,600);Verify("compact-auto",false);
        Check(Named<Button>("StampOptions").IsEffectivelyVisible,"compact options have a visible overflow button");
        var layout=Named<ComboBox>("StampLayout");
        layout.SelectedIndex=2;Settle();Verify("compact-bottom",true);
        layout.SelectedIndex=1;Settle();Verify("compact-side",false);
        var before=(int[,])w.OpenTiles.Clone();
        int tile=before.Cast<int>().First(t=>t>=0&&t!=before[10,10]);
        w.TestSetBrush(new[,]{{tile}});
        layout.SelectedIndex=2;Settle();layout.SelectedIndex=1;Settle();
        Check(w.BrushTile==tile,"layout changes preserve brush");
        w.MapGrid.TestPress(new PixelPoint(10,10),false);w.MapGrid.TestRelease(new PixelPoint(10,10));Settle();
        Check(w.OpenTiles[10,10]==tile,"stamp on compact map");
        Pump(w.UndoStep(true));Check(before.Cast<int>().SequenceEqual(w.OpenTiles.Cast<int>()),"undo restores compact map");
        var scratch=w.StampScratchToggle();scratch.IsChecked=true;scratch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Settle();
        Check(Named<DockPanel>("StampScratchRightDock").IsEffectivelyVisible&&Map().Viewport.Width>=300,"scratch shares available width");
        scratch.IsChecked=false;scratch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Settle();
        w.SetLayer(EditLayer.Events);Settle();w.SetLayer(EditLayer.Lower);Settle();Verify("compact-return",false);
        layout.SelectedIndex=0;Settle();MainWindow.GameFolderOverride=Path.Combine(folder,"settings");
        w.SetInterfaceSize(80);Resize(760,560);Verify("compact-80percent",false);
        w.SetInterfaceSize(100);Settle();Resize(1400,860);Settle();Verify("desktop-restored",true);
        log($"COMPACT STAMP: {checks} checks passed");
    }
}
