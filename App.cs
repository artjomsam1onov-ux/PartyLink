using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Shapes;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Input;
using Microsoft.Win32;

[assembly: AssemblyTitle("PartyLink")]
[assembly: AssemblyVersion("3.0.0.0")]

namespace PartyLink {
    class App {
        [STAThread] public static int Main(string[] args){
            try{
                if(args.Length==1&&args[0]=="--test")return Tests.Run();
                bool first;
                using(var mutex=new Mutex(true,@"Local\PartyLink.Epic.2",out first)){
                    if(!first){MessageBox.Show("PartyLink уже открыт.","PartyLink");return 0;}
                    var app=new Application();
                    var view=new App();
                    view.window.Loaded+=(s,e)=>view.Refresh();
                    return app.Run(view.window);
                }
            }catch(Exception e){
                if(args.Length>0){Console.Error.WriteLine(e);return 1;}
                MessageBox.Show(e.Message,"PartyLink");return 1;
            }
        }
        public Window window;
        T Get<T>(string name) where T:class =>window.FindName(name) as T;
        Button B(string name)=>Get<Button>(name);
        TextBlock Text(string name)=>Get<TextBlock>(name);
        StackPanel rows;
        TextBox input;
        CheckBox all;
        CancellationTokenSource job;
        bool busy=>job!=null;
        class Row {
            public Account a;
            public CheckBox box;
            public TextBlock status;
            public Border line;
            public Button button,options;
            public void Set(string message,string color="#AAACC4"){
                status.Text=message; status.Visibility=V(message.Length>0); status.ToolTip=message;status.Foreground=Brush(color);
            }
        }
        List<Row> entries=new List<Row>();
        static SolidColorBrush Brush(string hex){
            var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));b.Freeze();return b;
        }
        public App(){
            using(var xaml=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
                window=(Window)XamlReader.Load(xaml);
            window.MaxHeight=Math.Max(455,SystemParameters.WorkArea.Height);
            rows=Get<StackPanel>("Rows");input=Get<TextBox>("Nick");all=Get<CheckBox>("All");
            search=Get<TextBox>("Search");scroller=Get<ScrollViewer>("Scroller");
            search.TextChanged+=(s,e)=>Filter(true);
            search.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Down||e.Key==Key.Enter){e.Handled=true;FocusRow(Visible().FirstOrDefault());}};
            B("Clear").Click+=(s,e)=>{search.Clear();search.Focus();};
            B("Accounts").Click+=(s,e)=>Mode(false);
            B("Friends").Click+=(s,e)=>Mode(true);
            all.Click+=(s,e)=>{foreach(var r in Visible())r.box.IsChecked=all.IsChecked;Update();};
            B("Reset").Click+=(s,e)=>{foreach(var r in entries)r.box.IsChecked=false;Update();};
            input.TextChanged+=(s,e)=>{if(!busy){foreach(var r in entries)if(!r.a.savedDataBroken)r.Set("");Text("Progress").Text="";Notice("Проверка ищет точный ник Epic без отправки заявки.");Update();}};
            B("Reload").Click+=(s,e)=>Refresh();
            B("About").Click+=(s,e)=>MessageBox.Show(window,
                "«Войти» или клик по имени переключает аккаунт. Меню «⋯» открывает переименование и удаление.\n\nCtrl+F — поиск, ↑ и ↓ — навигация, F2 — переименовать, Delete — удалить, F5 — обновить.\n\nЧтобы добавить аккаунт, нажми «＋ Добавить → Новый аккаунт», войди в самом Epic Games Launcher, дождись библиотеки и выбери «Сохранить вход». Для повторного сохранения используй прежнюю метку.\n\nНа вкладке «Друзья» введи ник Epic и нажми «Проверить ник». Заявки отправляются отдельно после подтверждения.\n\nPartyLink 3.0 • GPL v3\nВстроен код TCNOco/TcNo-Acc-Switcher. Список профилей общий. Не удаляй папку %AppData%\\TcNo Account Switcher.","О PartyLink");
            B("Manage").Click+=(s,e)=>Menu(B("Manage"),Tuple.Create("Сохранить вход",(Action)SaveProfile),Tuple.Create("Новый аккаунт",(Action)NewProfile));
            B("Start").Click+=(s,e)=>Send();
            B("Preview").Click+=(s,e)=>Preview();
            B("Stop").Click+=(s,e)=>Cancel();
            window.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){if(busy)Cancel();else if(search.Text.Length>0)search.Clear();else if(friends)Mode(false);}
                if(busy)return;
                if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){search.Focus();search.SelectAll();e.Handled=true;}
                if(e.Key==Key.F5){Refresh();e.Handled=true;}
                if(e.Key==Key.PageDown||e.Key==Key.PageUp){if(e.Key==Key.PageDown)scroller.PageDown();else scroller.PageUp();e.Handled=true;}};
            window.Closing+=(s,e)=>{if(busy){e.Cancel=true;Cancel();}};
            Mode(false);
        }
        void Cancel(){job?.Cancel();Notice("Остановка после текущей операции. Уже отправленные заявки останутся в Epic.",true);}
        void Notice(string msg,bool error=false){
            Text("Status").Text=msg;
            Get<Ellipse>("Light").Fill=Brush(error?"#FFB88C":busy?"#BBA6FF":"#78DDC4");
        }
        void Error(Exception ex){Notice(Explain(ex),true);}
        static string Explain(Exception e){
            if(e is OperationCanceledException)return "Остановлено. Проверьте последнюю заявку в Epic.";
            if(e is Problem)return e.Message;
            if(e is IOException||e is UnauthorizedAccessException)return "Нет доступа к файлу. Проверьте права на запись в локальную папку PartyLink.";
            return "Не удалось выполнить операцию. Проверьте окно Epic Games. "+e.GetType().Name;
        }
        bool friends;
        TextBox search;
        ScrollViewer scroller;
        static readonly StringComparer Names=StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("ru-RU"),true);
        static bool Digit(char ch)=>ch>='0'&&ch<='9';
        static int CompareLabels(string left,string right){
            string a=(left??"").Trim(),b=(right??"").Trim();
            if(a.Length==0||b.Length==0)return b.Length.CompareTo(a.Length);
            int i=0,j=0;
            while(i<a.Length&&j<b.Length){
                bool digits=Digit(a[i]);
                if(digits!=Digit(b[j]))return digits?-1:1;
                int x=i,y=j;
                while(i<a.Length&&Digit(a[i])==digits)i++;
                while(j<b.Length&&Digit(b[j])==digits)j++;
                string p=a.Substring(x,i-x),q=b.Substring(y,j-y);
                int diff;
                if(digits){
                    string m=p.TrimStart('0'),n=q.TrimStart('0');
                    diff=m.Length.CompareTo(n.Length);
                    if(diff==0)diff=string.CompareOrdinal(m,n);
                    if(diff==0)diff=p.Length.CompareTo(q.Length);
                }else diff=Names.Compare(p,q);
                if(diff!=0)return diff;
            }
            return (a.Length-i).CompareTo(b.Length-j);
        }
        public static Account[] Sort(IEnumerable<Account> data)=>data.OrderBy(a=>a.displayName,Comparer<string>.Create(CompareLabels)).ThenBy(a=>a.uniqueId,StringComparer.Ordinal).ToArray();
        Row[] Chosen()=>entries.Where(r=>r.box.IsChecked==true).ToArray();
        IEnumerable<Row> Visible()=>entries.Where(r=>r.line.Visibility==Visibility.Visible);
        static Visibility V(bool show)=>show?Visibility.Visible:Visibility.Collapsed;
        void Mode(bool social){
            if(busy)return;
            friends=social;
            B("Accounts").Background=Brush(!friends?"#3B3559":"Transparent");
            B("Friends").Background=Brush(friends?"#3B3559":"Transparent");
            B("Accounts").Foreground=Brush(!friends?"#EFEAFF":"#ACADC2");
            B("Friends").Foreground=Brush(friends?"#EFEAFF":"#ACADC2");
            Get<Border>("InviteBar").Visibility=Get<Border>("SelectBar").Visibility=V(friends);
            Text("Progress").Text="";
            Update();
            Notice(friends?"Выбери отправителей и введи ник друга. Проверка не отправляет заявку.":"Меню «⋯» рядом с аккаунтом открывает переименование и удаление.");
        }
        void Filter(bool reset=false){
            var term=search.Text.Trim();
            foreach(var r in entries)r.line.Visibility=V((r.a.displayName??"").IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0);
            Text("SearchHint").Visibility=V(search.Text.Length==0);
            B("Clear").Visibility=V(search.Text.Length!=0);
            int count=Visible().Count();
            Text("Total").Text=term.Length==0?entries.Count.ToString():count+" / "+entries.Count;
            Text("Empty").Visibility=V(count==0);
            Text("Empty").Text=entries.Count==0?"Нажми «＋ Добавить», чтобы сохранить первый аккаунт.":"Совпадений нет. Измени запрос или очисти поиск.";
            if(reset)scroller.ScrollToTop();
            Update();
        }
        void Update(){
            var selected=Chosen();int n=selected.Length;
            var visible=Visible().ToArray();
            int hidden=selected.Count(r=>r.line.Visibility!=Visibility.Visible);
            Text("Selected").Text="Выбрано  "+n+" из "+entries.Count+(hidden>0?"  ·  скрыто "+hidden:"");
            Text("NickHint").Visibility=V(input.Text.Length==0);
            B("Reset").IsEnabled=!busy&&n>0;
            all.Content=search.Text.Trim().Length==0?"Выбрать все":"Все найденные";
            all.IsChecked=visible.Length>0&&visible.All(r=>r.box.IsChecked==true);
            all.IsEnabled=!busy&&visible.Length>0;
            search.IsEnabled=input.IsEnabled=!busy;
            foreach(string k in new[]{"Clear","Accounts","Friends","Reload","Manage"})B(k).IsEnabled=!busy;
            B("Preview").IsEnabled=!busy&&Social.Valid(input.Text.Trim());
            B("Start").IsEnabled=!busy&&n>0&&Social.Valid(input.Text.Trim());
            B("Start").Content=n==0?"Отправить":"Отправить  ·  "+n;
            B("Stop").Visibility=V(busy);
            foreach(var r in entries){
                r.box.Visibility=V(friends);
                r.button.Visibility=r.options.Visibility=V(!friends);
                r.line.IsEnabled=!busy;
                r.line.Background=Brush(friends&&r.box.IsChecked==true?"#302B4B":r.a.currentSession?"#1D3136":"Transparent");
                r.status.Visibility=V((friends||r.a.savedDataBroken||busy)&&r.status.Text.Length>0);
            }
        }
        CancellationToken Begin(){
            job=new CancellationTokenSource();Text("Progress").Text="";Update();return job.Token;
        }
        void End(){
            job.Dispose();job=null;Update();
            if(Get<Ellipse>("Light").Fill.ToString()=="#FFBBA6FF")Get<Ellipse>("Light").Fill=Brush("#78DDC4");
        }
        void Menu(Button anchor,params Tuple<string,Action>[] items){
            if(busy)return;
            var menu=CreateMenu(anchor,items);
            menu.IsOpen=true;
        }
        internal ContextMenu CreateMenu(Button anchor,params Tuple<string,Action>[] items){
            var menu=new ContextMenu{PlacementTarget=anchor,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom,Background=Brush("#252637"),BorderBrush=Brush("#494963"),Padding=new Thickness(4),MinWidth=185};
            foreach(var item in items){
                var option=new MenuItem{Header=item.Item1,FontSize=14,Padding=new Thickness(9,8,16,8),Foreground=Brush(item.Item1.StartsWith("Удалить")?"#FFB1BA":"#FFFFFF")};
                var template=new ControlTemplate(typeof(MenuItem));
                var border=new FrameworkElementFactory(typeof(Border));
                border.SetValue(Border.CornerRadiusProperty,new CornerRadius(6));
                border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(MenuItem.BackgroundProperty));
                border.SetValue(Border.PaddingProperty,new Thickness(12,9,16,9));
                var title=new FrameworkElementFactory(typeof(TextBlock));title.SetValue(TextBlock.TextProperty,item.Item1);
                border.AppendChild(title);template.VisualTree=border;
                var trigger=new Trigger{Property=MenuItem.IsHighlightedProperty,Value=true};trigger.Setters.Add(new Setter(MenuItem.BackgroundProperty,Brush("#41425A")));template.Triggers.Add(trigger);
                option.Template=template;
                option.Click+=(s,e)=>window.Dispatcher.BeginInvoke(item.Item2);
                menu.Items.Add(option);
            }
            return menu;
        }
        void Options(Row row)=>Menu(row.options,Tuple.Create("Переименовать",(Action)(()=>Rename(row))),Tuple.Create("Удалить из списка",(Action)(()=>Remove(row))));
        void Toggle(Row r){if(!busy){r.box.IsChecked=r.box.IsChecked!=true;Update();}}
        public void Populate(Account[] data){
            var selected=new HashSet<string>(Chosen().Select(r=>r.a.uniqueId));
            double offset=scroller.VerticalOffset;
            entries.Clear();rows.Children.Clear();
            string[] colors={"#C7B9FF","#80DECB","#FFBE99","#9EC6FF","#F2AED3"};
            foreach(var a in Sort(data)){
                var r=new Row{a=a};
                var grid=new Grid();
                foreach(int w in new[]{-1,36,0,-1,-1,-1})grid.ColumnDefinitions.Add(new ColumnDefinition{Width=w<0?GridLength.Auto:w==0?new GridLength(1,GridUnitType.Star):new GridLength(w)});
                Action<UIElement,int> add=(el,i)=>{Grid.SetColumn(el,i);grid.Children.Add(el);};
                var name=String.IsNullOrWhiteSpace(a.displayName)?"Профиль "+a.uniqueId.Substring(0,6):a.displayName;
                r.box=new CheckBox{IsChecked=selected.Contains(a.uniqueId),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,4,0)};
                System.Windows.Automation.AutomationProperties.SetName(r.box,"Выбрать "+name);
                r.box.Click+=(s,e)=>Update();add(r.box,0);
                string color=colors[entries.Count%colors.Length];
                var avatar=new Border{Background=Brush("#2E3046"),Width=28,Height=28,CornerRadius=new CornerRadius(9),HorizontalAlignment=HorizontalAlignment.Left,
                    Child=new TextBlock{Text=name.Length<=2?name:System.Globalization.StringInfo.GetNextTextElement(name).ToUpperInvariant(),FontWeight=FontWeights.SemiBold,FontSize=12,Foreground=Brush(color),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
                if(name.All(Digit)){
                    avatar.Child=new System.Windows.Shapes.Path{Data=Geometry.Parse("M 10,4 A 3,3 0 1 1 4,4 A 3,3 0 1 1 10,4 M 1,15 C 1,7 13,7 13,15"),Stroke=Brush(color),StrokeThickness=1.6,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
                }
                add(avatar,1);
                var info=new Grid{Margin=new Thickness(2,0,6,0),Background=Brush("Transparent"),Cursor=Cursors.Hand};
                info.Children.Add(new TextBlock{Text=name,FontSize=15,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,ToolTip=name});
                info.MouseLeftButtonUp+=(s,e)=>{if(friends)Toggle(r);else if(!busy)Single(r);};
                avatar.MouseLeftButtonUp+=(s,e)=>{if(friends)Toggle(r);else if(!busy)Single(r);};
                avatar.Cursor=Cursors.Hand;
                add(info,2);
                r.status=new TextBlock{MaxWidth=220,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0),FontSize=12,TextTrimming=TextTrimming.CharacterEllipsis};
                r.Set(a.savedDataBroken?"Нужен повторный вход":"","#FFB88C");add(r.status,3);
                r.button=new Button{Width=85,Padding=new Thickness(5,4,5,4),FontSize=13,VerticalAlignment=VerticalAlignment.Center,ToolTip="Открыть профиль в Epic"};
                Paint(r);
                r.button.Click+=(s,e)=>Single(r);add(r.button,4);
                r.options=new Button{Content="⋯",Background=Brush("Transparent"),Foreground=Brush("#B2B4CD"),FontSize=19,Padding=new Thickness(7,0,7,3),Margin=new Thickness(7,0,0,0),ToolTip="Переименовать или удалить"};
                System.Windows.Automation.AutomationProperties.SetName(r.options,"Меню аккаунта "+name);
                r.options.Click+=(s,e)=>Options(r);add(r.options,5);
                r.line=new Border{Child=grid,Padding=new Thickness(11,4,5,4),MinHeight=39,Margin=new Thickness(0,1,0,0),CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),BorderBrush=Brush("Transparent")};
                r.line.MouseRightButtonUp+=(s,e)=>{if(!friends)Options(r);};
                r.line.MouseEnter+=(s,e)=>r.line.BorderBrush=Brush("#494963");
                r.line.MouseLeave+=(s,e)=>r.line.BorderBrush=Brush("Transparent");
                r.line.PreviewKeyDown+=(s,e)=>{
                    if(busy)return;
                    if(!friends&&e.Key==Key.F2){e.Handled=true;Rename(r);}
                    if(!friends&&e.Key==Key.Delete){e.Handled=true;Remove(r);}
                    if(e.Key==Key.Up||e.Key==Key.Down){
                        var shown=Visible().ToList();int k=shown.IndexOf(r)+(e.Key==Key.Up?-1:1);e.Handled=true;
                        if(k<0)search.Focus();else if(k<shown.Count)FocusRow(shown[k]);
                    }
                };
                entries.Add(r);rows.Children.Add(r.line);
            }
            Filter();scroller.ScrollToVerticalOffset(offset);
        }
        void FocusRow(Row r){if(r==null)return;r.line.BringIntoView();if(friends)r.box.Focus();else r.button.Focus();}
        void Paint(Row r){
            r.button.Content=r.a.currentSession?"●  Активен":"Войти";
            r.button.Background=Brush(r.a.currentSession?"Transparent":"#2A2B3F");
            r.button.Foreground=Brush(r.a.currentSession?"#78DDC4":"#E3E4F6");
        }
        async void Refresh(){
            if(busy)return;
            Begin();Notice("Получаем профили Epic Games…");
            try{
                var data=await Task.Run(()=>Switcher.List());
                Populate(data);var active=data.FirstOrDefault(a=>a.currentSession);
                Notice(active==null?"Войди в Epic Games или выбери сохранённый профиль.":"Активный профиль   ·   "+active.displayName);
            }catch(Exception ex){Populate(new Account[0]);Text("Empty").Text="Не удалось загрузить список профилей.";Error(ex);}
            finally{End();}
        }
        void Mark(Row active){
            foreach(var r in entries){r.a.currentSession=r==active;Paint(r);}
            Update();
        }
        void Remove(Row row){
            if(busy)return;
            var account=row.a;
            string detail="Удалить «"+account.displayName+"» из общего списка PartyLink и TcNo?\n\nСохранённый вход будет удалён с этого компьютера. Сама учётная запись Epic и игры сохранятся. Чтобы вернуть профиль, потребуется войти и сохранить его снова.";
            if(account.currentSession)detail+="\n\nСейчас этот аккаунт активен. После удаления выйди из него в Epic перед переключением.";
            if(MessageBox.Show(window,detail,"Удалить сохранённый профиль?",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes)
                EditProfile(account,"",true);
        }
        void Rename(Row row){
            if(busy)return;
            var a=row.a;
            var panel=new StackPanel{Margin=new Thickness(22)};
            var dlg=new Window{Owner=window,Title="Переименовать аккаунт",WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=410,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,Background=Brush("#1B1C29"),Foreground=Brush("#F6F6FE"),FontSize=14,Content=panel};
            panel.Children.Add(new TextBlock{Text="Новое название",FontSize=19,FontWeight=FontWeights.SemiBold});
            panel.Children.Add(new TextBlock{Text="Изменится метка в PartyLink и TcNo. Ник Epic останется прежним.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,12)});
            var inputName=new TextBox{MaxLength=60,Padding=new Thickness(10),Text=a.displayName,FontSize=16,Background=Brush("#11121B"),Foreground=Brush("#FFFFFF"),CaretBrush=Brush("#FFFFFF")};
            panel.Children.Add(inputName);
            var warning=new TextBlock{Foreground=Brush("#FFAFB8"),MinHeight=28,Margin=new Thickness(0,6,0,0),TextWrapping=TextWrapping.Wrap,FontSize=13};
            panel.Children.Add(warning);
            var buttons=new StackPanel{HorizontalAlignment=HorizontalAlignment.Right,Orientation=Orientation.Horizontal};
            var cancel=new Button{IsCancel=true,Content="Отмена",Style=(Style)window.FindResource(typeof(Button)),Margin=new Thickness(0,0,8,0)};
            var ok=new Button{IsDefault=true,Content="Сохранить",Style=(Style)window.FindResource(typeof(Button)),IsEnabled=false,Background=Brush("#B9AAFF"),Foreground=Brush("#18132D")};
            buttons.Children.Add(cancel);buttons.Children.Add(ok);panel.Children.Add(buttons);
            inputName.TextChanged+=(s,e)=>{
                string name=inputName.Text.Trim();
                bool duplicate=entries.Any(r=>r!=row&&string.Equals(name,r.a.displayName,StringComparison.OrdinalIgnoreCase));
                warning.Text=duplicate?"Это название уже занято.":name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars())>=0||name.EndsWith(".")?"Недопустимый символ в названии.":"";
                ok.IsEnabled=warning.Text==""&&name.Length>0&&name!=a.displayName;
            };
            ok.Click+=(s,e)=>dlg.DialogResult=true;
            dlg.Loaded+=(s,e)=>{inputName.Focus();inputName.SelectAll();};
            if(dlg.ShowDialog()==true)EditProfile(a,inputName.Text.Trim(),false);
        }
        async void EditProfile(Account account,string name,bool remove){
            if(busy)return;
            Begin();Notice(remove?"Удаляем сохранённый профиль…":"Сохраняем название…");
            bool committed=false;
            try{
                await Task.Run(()=>Switcher.Edit(account,name,remove));
                committed=true;
                var data=await Task.Run(()=>Switcher.List());
                if(!remove)search.Clear();
                Populate(data);
                Notice(remove?"Профиль «"+account.displayName+"» удалён из списка.":"Новое название   ·   "+name);
                if(!remove) _ = window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(()=>FocusRow(entries.FirstOrDefault(r=>r.a.uniqueId==account.uniqueId))));
            }catch(Exception e){
                if(committed){Populate(new Account[0]);Notice("Изменения сохранены. Обнови список клавишей F5.",true);}
                else Error(e);
            }finally{End();}
        }
        async void NewProfile(){
            if(busy||MessageBox.Show(window,"Epic перезапустится и выйдет из текущего аккаунта. Сохранённые профили останутся в списке.\n\nПосле входа в другой аккаунт нажми «Сохранить вход». Продолжить?","Новый аккаунт",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            Begin();Notice("Открываем окно входа Epic Games…");
            try{
                await Task.Run(()=>Switcher.StartLogin());
                Mark(null);Notice("Войди в самом лаунчере Epic и нажми «＋ Добавить → Сохранить вход».");
            }catch(Exception e){Error(e);}finally{End();}
        }
        async void SaveProfile(){
            if(busy)return;
            var panel=new StackPanel{Margin=new Thickness(23)};
            var dlg=new Window{Owner=window,Title="Сохранить вход",WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=420,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,Background=Brush("#1B1C29"),Foreground=Brush("#F6F6FE"),FontSize=14,Content=panel};
            panel.Children.Add(new TextBlock{Text="Метка текущего аккаунта Epic",FontSize=19,FontWeight=FontWeights.SemiBold});
            panel.Children.Add(new TextBlock{Text="Сначала войди в Epic. Укажи короткую метку, например «Основной». Для обновления укажи ту же метку. Лаунчер может перезапуститься.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,7,0,15)});
            var field=new TextBox{MaxLength=60,Padding=new Thickness(9),FontSize=16,Background=Brush("#12121C"),Foreground=Brush("#F6F6FE"),CaretBrush=Brush("#FFFFFF")};
            panel.Children.Add(field);
            var button=new Button{Content="Сохранить",Padding=new Thickness(10),Margin=new Thickness(0,16,0,0),IsDefault=true,IsEnabled=false};
            field.TextChanged+=(s,e)=>button.IsEnabled=field.Text.Trim().Length>0;
            button.Click+=(s,e)=>dlg.DialogResult=true;
            dlg.Loaded+=(s,e)=>field.Focus();panel.Children.Add(button);
            if(dlg.ShowDialog()!=true)return;
            string name=field.Text.Trim();
            Begin();Notice("Сохраняем профиль…");
            try{
                await Task.Run(()=>Switcher.Save(name));
                Populate(await Task.Run(()=>Switcher.List()));Notice("Профиль «"+name+"» сохранён.");
            }catch(Exception e){Error(e);}finally{End();}
        }
        async void Single(Row r){
            if(busy)return;
            var ct=Begin();r.Set("Переключение…");Notice("Переключение на «"+r.a.displayName+"». Дождись окна Epic.");
            try{await Task.Run(()=>Switcher.Switch(r.a,ct));Mark(r);r.Set("");Notice("Активный профиль   ·   "+r.a.displayName);}
            catch(Exception e){Error(e);r.Set("Вход не подтверждён","#FFB88C");}
            finally{End();}
        }
        async void Preview(){
            if(busy)return;string nick=input.Text.Trim();var ct=Begin();
            try{
                var social=new Social(ct,m=>window.Dispatcher.Invoke(()=>Notice(m+" · без отправки")));
                var message=await Task.Run(()=>social.Run(nick,null));
                Notice(message);
            }catch(Exception e){Error(e);}
            finally{End();}
        }
        async void Send(){
            if(busy)return;
            var chosen=Chosen();string nick=input.Text.Trim();
            if(!Social.Valid(nick)||chosen.Length==0)return;
            var names=String.Join(", ",chosen.Select(r=>r.a.displayName));
            if(MessageBox.Show(window,"Получатель в Epic Games\n«"+nick+"»\n\nПрофили Epic ("+chosen.Length+")\n"+names+
                "\n\nPartyLink будет перезапускать Epic. Закрой игру и не меняй аккаунт во время работы. Отправляй заявки только если игрок их ждёт.\n\nНачать отправку?",
                "Подтвердить заявки",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            search.Clear();var ct=Begin();int done=0,sent=0,uncertain=0,skipped=0;
            foreach(var item in chosen)item.Set("В очереди","#BCAFFF");
            try{
                foreach(var row in chosen){
                    ct.ThrowIfCancellationRequested();
                    Text("Progress").Text=(done+1)+" / "+chosen.Length;
                    Action<string> show=m=>window.Dispatcher.Invoke(()=>{row.Set(m,"#C5B9FF");Notice(row.a.displayName+"   ·   "+m);row.line.BringIntoView();});
                    try{
                        string result=await Task.Run(()=>{
                            if(Journal.Seen(Journal.Key(row.a,nick)))return "Попытка уже была";
                            show("Переключение");
                            Switcher.Switch(row.a,ct);
                            window.Dispatcher.Invoke(()=>Mark(row));
                            return new Social(ct,show).Run(nick,row.a);
                        });
                        if(result=="Отправлено"){sent++;row.Set(result,"#78DDC4");}
                        else if(result=="Попытка без подтверждения"){uncertain++;row.Set(result,"#FFB88C");}
                        else{skipped++;row.Set(result);}
                        done++;
                    }catch(Exception ex){
                        row.Set(Explain(ex),"#FFB88C");throw;
                    }
                    if(done<chosen.Length)await Task.Delay(2500,ct);
                }
                Notice("Подтверждено Epic — "+sent+". Без подтверждения — "+uncertain+". Пропущено — "+skipped+".",uncertain>0);
            }catch(Exception ex){
                foreach(var row in chosen.Where(r=>r.status.Text=="В очереди"))row.Set("Не обработан");
                Error(ex);
            }finally{Text("Progress").Text=done+" / "+chosen.Length;End();window.Activate();}
        }
    }
}

