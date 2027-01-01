using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Triforge.Editor.Engine;
using Triforge.Editor.Views;

namespace Triforge.Editor;

internal static partial class SelfTest
{
    private static void LearningLabTest(MainWindow w,string folder,Action<string> log)
    {
        int count=0;
        void Check(bool ok,string message){if(!ok)throw new Exception(message);log($"PASS {++count:00}: {message}");}
        void Settle()=>Pump(Task.Delay(180));
        T FindControl<T>(Window host,string name) where T:Control=>host.GetVisualDescendants().OfType<T>().First(c=>c.Name==name);
        void Click(Button b){b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Settle();}
        void Shot(Window host,string name){Settle();Snap(host,Path.Combine(folder,name+".png"));}
        var book=w.BookModel.ToJson();var terrain=w.DecorModel.ToJson();int journal=w.JournalCount;
        w.TestKey(Avalonia.Input.Key.F1,KeyModifiers.Control);Settle();
        Check(w.GuideWindow!=null,"Contextual guide opens");
        Shot(w.GuideWindow,"01-guide");
        Click(FindControl<Button>(w.GuideWindow,"GuideLearningLab"));
        var lab=w.LearningLabWindow;
        Check(lab!=null&&lab.IsVisible,"Learning lab opens from prominent guide button");
        var choice=FindControl<ComboBox>(lab,"LabChoice");
        for(int i=0;i<choice.ItemCount;i++)
        {
            choice.SelectedIndex=i;Settle();
            string name=choice.SelectedItem.ToString().Split(' ')[0];
            Click(FindControl<Button>(lab,"LabAlternative"));
            Check(FindControl<TextBlock>(lab,"LabFeedback").Text.StartsWith("Not quite"),name+" offers feedback without advancing");
            Click(FindControl<Button>(lab,"LabCorrect"));Shot(lab,"lab-"+name);
            for(int j=0;j<12&&FindControl<Button>(lab,"LabCorrect").IsVisible;j++)Click(FindControl<Button>(lab,"LabCorrect"));
            Check(FindControl<TextBlock>(lab,"LabProgress").Text.Contains("complete"),name+" completes through the interactive exercise");
        }
        lab.Width=450;lab.Height=500; choice.SelectedIndex=2;Settle();Shot(lab,"lab-compact");
                choice.SelectedIndex=1;Settle();
        Click(FindControl<Button>(lab,"LabWatch"));for(int i=0;i<12&&!FindControl<TextBlock>(lab,"LabProgress").Text.Contains("STEP 2");i++)Pump(Task.Delay(500));Settle();
        Check(FindControl<TextBlock>(lab,"LabProgress").Text.Contains("STEP 2"),"Watch demonstration advances automatically");
        Click(FindControl<Button>(lab,"LabWatch"));
        Click(FindControl<Button>(lab,"LabLive"));
        Check(w.LearningLabWindow==null&&w.GuideWindow==null&&FindControl<TextBlock>(w,"FirstEditHint")!=null,"Live lesson opens the real guided Stamp workflow");
        var finish=w.GetVisualDescendants().OfType<Button>().First(b=>b.Content?.ToString()=="End guide"||b.Content?.ToString()=="Finish");
        Click(finish);
        Check(w.BookModel.ToJson()==book&&w.DecorModel.ToJson()==terrain&&w.JournalCount==journal,"All exercises leave project data and undo history unchanged");
        w.Width=1600;w.Height=900;Settle();w.FitMap();
        Shot(w,"02-stamp");
        Click(w.EventMode);Pump(w.WorkspaceSwitch);Settle();Shot(w,"03-place-events");
        Click(w.StampMode);Pump(w.WorkspaceSwitch);
        if(w.EmptyProject)
        {
            Click(w.PaintMode);Pump(w.WorkspaceSwitch);Shot(w,"04-paint");
            Click(w.BuildMode);Pump(w.WorkspaceSwitch);Shot(w,"05-build");
            Click(w.GenerateMode);Pump(w.WorkspaceSwitch);Shot(w,"06-generate");
            if(w.GeneratorButtons.TryGetValue("Terrain",out var terrainButton)){
                Click(terrainButton);if(w.Shapes!=null){Pump(w.Shapes.Pending);Shot(w,"07-terrain-preview");w.FinishGenerator(false);Settle();}
            }
            Click(w.StampMode);Pump(w.WorkspaceSwitch);
        }
        else
        {
            Click(w.DungeonTab);Pump(w.DungeonOverviewAction);Pump(w.DungeonOverviewDraw);Shot(w,"08-dungeon-overview");
            w.ShowEditor();
        }
        w.ShowOverview();if(w._overview!=null)Pump(w._overview.Pending);Shot(w,"09-world-overview");w.ShowEditor();
        w.ShowCampaign();Shot(w,"10-campaign");w.ShowEditor();
        w.TestDatabaseWindow=db=>{
            db.Width=1450;db.Height=850;db.Show();Settle();
            foreach(var c in new[]{"Enemies","Bosses","People","Traps","Items","Drops","Shops","Dungeons","Places","Game start","Music","Sounds","HUD","Menus & title","Texts","Link"})
            {
                db.ShowCategory(c);Settle();Shot(db,"db-"+c.Replace(' ','-').Replace("&","and"));
            }
            db.Close();
        };
        try{Pump(w.EditDatabase());}finally{w.TestDatabaseWindow=null;}
        log("Learning lab gallery complete");
    }
}
