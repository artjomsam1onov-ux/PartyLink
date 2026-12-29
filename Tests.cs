using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading;
namespace PartyLink {
    static class Tests {
        static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);}
        public static int Run(){
            Check(Social.ExactName("Test_Name","Test_Name","test_name"),"case");
            Check(!Social.ExactName("MihailC TestPlayer","MihailC","TestPlayer"),"external alias");
            Check(!Social.ExactName("Test Player","Test Player","Test"),"prefix");
            Check(!Social.ExactName("TestPlayer_0407","TestPlayer_0407","TestPlayer"),"suffix");
            Check(!Social.Valid("bad\nname")&&!Social.Valid("ab\u202Ecd")&&Social.Valid("Космос 44"),"validation");
            string id=new string('a',32);
            string row="{\"uniqueId\":\""+id+"\",\"displayName\":\"Demo\"}";
            var data=Switcher.Parse("{\"platform\":\"Epic Games\",\"accounts\":["+row+","+row+"]}");
            Check(data.Length==1&&data[0].displayName=="Demo","parse");
            Check(Journal.Key(data[0],"Космос")==Journal.Key(data[0],"КОСМОС"),"duplicate");
            try{Switcher.Parse("{\"platform\":\"Steam\",\"accounts\":[]}");throw new Exception("platform");}catch(Problem){}
            var app=new Application();
            var view=new App();
            var items=new[]{"10","1","пример","5","7","2","4","6","9","8","3"}.Select((label,i)=>new Account{displayName=label, uniqueId=(i+1).ToString("x32"),currentSession=label=="7"}).ToArray();
            Check(string.Join(",",App.Sort(items).Select(a=>a.displayName))=="1,2,3,4,5,6,7,8,9,10,пример","numeric order");
            var mixed=new[]{"Бета","акк 20","акк 2","12","009","1","1000000000000000000000000000000000"};
            Check(string.Join(",",App.Sort(mixed.Select(s=>new Account{displayName=s})).Select(a=>a.displayName))=="1,009,12,1000000000000000000000000000000000,акк 2,акк 20,Бета","natural sort");
            view.Populate(items);
            var window=view.window;
            var menu=view.CreateMenu((Button)window.FindName("Manage"),Tuple.Create("Переименовать",(Action)(()=>{})),Tuple.Create("Удалить из списка",(Action)(()=>{})));
            foreach(MenuItem item in menu.Items){item.ApplyTemplate();item.Measure(new Size(230,60));Check(item.DesiredSize.Width>60,"menu");}
            var filter=(TextBox)window.FindName("Search");
            var list=(StackPanel)window.FindName("Rows");
            filter.Text="1";
            Check(list.Children.Cast<UIElement>().Count(x=>x.Visibility==Visibility.Visible)==2,"search");
            filter.Text="мЕР";
            Check(list.Children.Cast<UIElement>().Count(x=>x.Visibility==Visibility.Visible)==1,"cyrillic filter");
            filter.Clear();
            Action<string> tap=key=>((Button)window.FindName(key)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            tap("Friends");
            var nick=(TextBox)window.FindName("Nick");nick.Text="SkyRunner";
            Check(((Button)window.FindName("Preview")).IsEnabled,"preview");
            Check(!((Button)window.FindName("Start")).IsEnabled,"no accounts");
            var all=(CheckBox)window.FindName("All");all.IsChecked=true;all.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(((Button)window.FindName("Start")).IsEnabled&&((TextBlock)window.FindName("Selected")).Text.Contains("11 из 11"),"select all");
            tap("Reset");filter.Text="1";all.IsChecked=true;all.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(((TextBlock)window.FindName("Selected")).Text.Contains("2 из 11"),"only filtered");
            filter.Clear();view.Populate(items);
            Check(((TextBlock)window.FindName("Selected")).Text.Contains("2 из 11"),"preserve selection");
            if(Environment.GetEnvironmentVariable("FRIENDS_VIEW")!="1")tap("Accounts");
            var grid=(Grid)window.Content;
            grid.DataContext=window.DataContext;
            grid.Measure(new Size(734,661));grid.Arrange(new Rect(0,0,734,661));grid.UpdateLayout();
            if(Environment.GetEnvironmentVariable("PARTYLINK_RENDER")=="1"){
                var bmp=new RenderTargetBitmap(734,661,96,96,PixelFormats.Pbgra32);
                bmp.Render(grid);
                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
                using(var f=File.Create("sample.png"))encoder.Save(f);
            }
            if(Environment.GetEnvironmentVariable("PARTYLINK_LIST")=="1"){
                var profiles=Switcher.List();view.Populate(profiles);Console.WriteLine("Embedded profiles: "+profiles.Length);
            }
            Console.WriteLine("PartyLink self-test OK");return 0;
        }
    }
}


