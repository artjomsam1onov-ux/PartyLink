using System;
using System.Linq;
using System.Threading;
using System.Diagnostics;
using System.Collections.Generic;
using System.Windows.Automation;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Text;
using A=System.Windows.Automation.AutomationElement;

namespace PartyLink {
    sealed class Social {
        delegate bool WindowCallback(IntPtr hwnd,IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumWindows(WindowCallback callback,IntPtr data);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd,int cmd);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd,StringBuilder title,int size);
        readonly CancellationToken token;
        readonly Action<string> report;
        IntPtr hwnd;
        int pid;
        public Social(CancellationToken t,Action<string> show){token=t; report=show;}
        static bool Eq(string a,string b)=>String.Equals((a??"").Trim().Normalize(),b.Trim().Normalize(),StringComparison.OrdinalIgnoreCase);
        static bool Label(string s,params string[] candidates)=>candidates.Any(x=>Eq(s,x));
        public static bool Valid(string s)=>!String.IsNullOrWhiteSpace(s)&&s.Length<=64&&s.All(c=>!char.IsControl(c)&&Char.GetUnicodeCategory(c)!=UnicodeCategory.Format&&Char.GetUnicodeCategory(c)!=UnicodeCategory.LineSeparator&&Char.GetUnicodeCategory(c)!=UnicodeCategory.ParagraphSeparator)&&s.IndexOf('@')<0;
        static bool IsAdd(string s)=>Label(s,"Добавить в друзья","Add Friend","Add as Friend","Send Friend Request","Отправить запрос на добавление в друзья");
        static bool IsSent(string s)=>Label(s,"Запрос отправлен","Запрос на добавление в друзья отправлен","Отменить запрос","Отменить запрос на добавление в друзья","Friend request sent","Request sent","Cancel Request","Cancel Friend Request","Pending","Ожидает подтверждения");
        public static bool ExactName(string item,string group,string target)=>Eq(group,target)&&(Eq(item,target)||item.StartsWith(group+" ",StringComparison.OrdinalIgnoreCase));
        void Pause(int ms=450){if(token.WaitHandle.WaitOne(ms))token.ThrowIfCancellationRequested();}
        T Wait<T>(int seconds,Func<T> probe,string error) where T:class {
            var time=Stopwatch.StartNew();
            do{
                token.ThrowIfCancellationRequested();
                try{var value=probe(); if(value!=null)return value;}
                catch(ElementNotAvailableException){} catch(COMException){}
                Pause();
            }while(time.Elapsed.TotalSeconds<seconds);
            throw new Problem(error);
        }
        static IntPtr Locate(){
            var ids=new HashSet<int>(Process.GetProcessesByName("EpicGamesLauncher").Select(x=>x.Id));
            var windows=new List<IntPtr>();
            EnumWindows((h,unused)=>{
                int owner; GetWindowThreadProcessId(h,out owner);
                if(ids.Contains(owner)&&IsWindowVisible(h)){
                    var b=new StringBuilder(160);GetWindowText(h,b,b.Capacity);
                    if(Eq(b.ToString(),"Epic Games Launcher"))windows.Add(h);
                }
                return true;
            },IntPtr.Zero);
            if(windows.Count>1)throw new Problem("Открыто несколько окон Epic. Оставьте одно.");
            return windows.SingleOrDefault();
        }
        void Guard(){
            token.ThrowIfCancellationRequested();
            int current; GetWindowThreadProcessId(hwnd,out current);
            if(current!=pid||!IsWindowVisible(hwnd)||IsIconic(hwnd))throw new Problem("Окно Epic закрылось или свёрнуто.");
        }
        A Root(){Guard();return A.FromHandle(hwnd);}
        static A[] All(A root,ControlType type){
            var cond=new PropertyCondition(A.ControlTypeProperty,type);
            return root.FindAll(TreeScope.Descendants,cond).Cast<A>().ToArray();
        }
        static A Id(A root,string id)=>root.FindFirst(TreeScope.Descendants,new PropertyCondition(A.AutomationIdProperty,id));
        static string Name(A e)=>e.Current.Name??"";
        static A Button(A root,params string[] names){
            var conds=names.Select(s=>(Condition)new PropertyCondition(A.NameProperty,s,PropertyConditionFlags.IgnoreCase)).ToArray();
            var cond=new AndCondition(new PropertyCondition(A.ControlTypeProperty,ControlType.Button),conds.Length==1?conds[0]:new OrCondition(conds));
            var found=root.FindAll(TreeScope.Descendants,cond).Cast<A>().Where(b=>b.Current.IsEnabled&&!b.Current.IsOffscreen).ToArray();
            return found.Length==1?found[0]:null;
        }
        static InvokePattern ActionFor(A button){
            object obj;
            if(button==null||!button.Current.IsEnabled||button.Current.IsOffscreen||!button.TryGetCurrentPattern(InvokePattern.Pattern,out obj))
                throw new Problem("Кнопка Epic недоступна. Разверните окно и проверьте панель общения.");
            return (InvokePattern)obj;
        }
        void Press(A button){var action=ActionFor(button); Guard();action.Invoke();Pause(650);}
        static A Field(A root){
            var fields=All(root,ControlType.Edit).Where(e=>!e.Current.IsPassword&&Label(Name(e).TrimEnd('.','…'),"Поиск игроков","Искать игроков","Search players","Search for players","Find players")).ToArray();
            return fields.Length==1?fields[0]:null;
        }
        A OpenSearch(bool preview){
            report("Ожидание окна Epic");
            Wait(preview?5:65,()=>{hwnd=Locate(); return hwnd==IntPtr.Zero?null:"ok";},"Откройте новый Epic Games Launcher и войдите в аккаунт.");
            GetWindowThreadProcessId(hwnd,out pid);
            if(IsIconic(hwnd)){ShowWindowAsync(hwnd,9);Pause(1000);}
            report("Панель общения");
            bool opened=false,switched=false,clicked=false;
            return Wait(preview?16:55,()=>{
                var root=Root();
                var field=Field(root);
                if(field!=null)return field;
                var tab=Id(root,"nav-friends");
                if(tab==null){
                    var open=Button(root,"Панель общения","Social Panel","Social","Open social panel","Открыть панель общения");
                    if(!opened&&open!=null){opened=true;Press(open);}
                    return null;
                }
                var panel=Id(root,"panel-tab-panel-friends");
                if(panel==null){
                    object pat;
                    if(!switched&&tab.TryGetCurrentPattern(SelectionItemPattern.Pattern,out pat)){
                        switched=true;((SelectionItemPattern)pat).Select();Pause();
                    }
                    return null;
                }
                var button=Button(panel,"Добавить в друзья","Добавить друзей","Add Friend","Add Friends");
                if(button!=null&&!clicked){clicked=true;Press(button);}
                return null;
            },"Откройте «Панель общения → Друзья → Добавить в друзья». Проверьте вход в Epic.");
        }
        static ValuePattern ValueOf(A field){
            object obj;
            if(field==null||!field.TryGetCurrentPattern(ValuePattern.Pattern,out obj))throw new Problem("Поле поиска Epic недоступно.");
            return (ValuePattern)obj;
        }
        sealed class Result {public A Add;public bool Sent;}
        Result Read(string nick){
            var root=Root();
            var field=Field(root);
            if(field==null||!Eq(ValueOf(field).Current.Value,nick))throw new Problem("Запрос изменился. Поиск остановлен.");
            // Restrict matches to the search list, not the library, suggestions or chat.
            var scope=TreeWalker.ControlViewWalker.GetParent(field);
            A[] rows=null;
            for(int k=0;k<4&&scope!=null;k++){
                if(scope.Current.ControlType==ControlType.Document)break;
                rows=All(scope,ControlType.ListItem);
                if(rows.Length>0)break;
                scope=TreeWalker.ControlViewWalker.GetParent(scope);
            }
            if(rows==null||rows.Length==0)return null;
            Result result=null;
            foreach(var row in rows){
                string title=Name(row);
                if(!Eq(title,nick)&&!title.StartsWith(nick+" ",StringComparison.OrdinalIgnoreCase))continue;
                // The first named group is the Epic display name, subsequent groups may be external aliases.
                var group=All(row,ControlType.Group).Select(Name).FirstOrDefault(n=>!String.IsNullOrWhiteSpace(n));
                if(group==null||!ExactName(title,group,nick))continue;
                if(result!=null)throw new Problem("Найдено несколько совпадений. Проверьте ник.");
                var buttons=All(row,ControlType.Button);
                var actions=buttons.Where(b=>IsAdd(Name(b))).ToArray();
                var sent=buttons.Any(b=>IsSent(Name(b)))||All(row,ControlType.Text).Any(t=>IsSent(Name(t)));
                result=new Result{Sent=sent,Add=actions.Length==1?actions[0]:null};
            }
            return result;
        }
        public string Run(string nick,Account account){
            bool preview=account==null;
            if(!Valid(nick))throw new Problem("Введите отображаемое имя Epic.");
            string key=preview?null:Journal.Key(account,nick);
            if(!preview&&Journal.Seen(key))return "Попытка уже была";
            var edit=OpenSearch(preview);
            report("Поиск игрока");
            var value=ValueOf(edit);
            if(!Eq(value.Current.Value,nick)){
                Guard();edit.SetFocus();Pause(120);Guard();value.SetValue(nick);
            }
            Pause(1100);
            var first=Wait(12,()=>Read(nick),"Точного ника нет в выдаче. Проверьте имя Epic и подключение.");
            if(first.Sent)return "Уже отправлено";
            if(first.Add==null||!first.Add.Current.IsEnabled)return "Нет доступной кнопки добавления";
            if(preview){ActionFor(first.Add);return "Ник найден. Кнопка добавления доступна. Заявка не отправлена.";}
            Pause(550);
            var fresh=Read(nick);
            if(fresh==null||fresh.Sent||fresh.Add==null||!IsAdd(Name(fresh.Add))||Locate()!=hwnd)
                throw new Problem("Результат изменился. Отправка отменена.");
            var send=ActionFor(fresh.Add);
            if(!Switcher.Active(account))throw new Problem("Сменился аккаунт Epic. Отправка отменена.");
            Guard();
            Journal.Record(key); // Commit before invoking. Never silently retry an uncertain delivery.
            report("Проверка отправки");
            try{
                Guard();
                send.Invoke();
                Pause(1000);
                Wait(7,()=>Read(nick)?.Sent==true?"ok":null,"");
                return "Отправлено";
            }catch(OperationCanceledException){throw;}
            catch{return "Попытка без подтверждения";}
        }
    }
}
