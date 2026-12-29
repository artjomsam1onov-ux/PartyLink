using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Diagnostics;
using System.Threading;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Reflection;

// PartyLink 2. GPL-3.0. PartyCore uses the original TcNo platform service.
namespace PartyLink {
    public class Problem : Exception { public Problem(string message):base(message){} }
    public class Account {
        public string uniqueId {get;set;}
        public string displayName {get;set;}
        public bool currentSession {get;set;}
        public bool savedDataBroken {get;set;}
    }
    public class Listing {
        public string platform {get;set;}
        public string error {get;set;}
        public string active {get;set;}
        public string launcher {get;set;}
        public Account[] accounts {get;set;}
    }
    static class Switcher {
        public static string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PartyLink");
        [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr LoadLibraryEx(string name,IntPtr file,int flags);
        [DllImport("kernel32",CharSet=CharSet.Ansi,ExactSpelling=true)]
        static extern IntPtr GetProcAddress(IntPtr handle,string name);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate int Bridge(byte[] operation,byte[] parameter,[Out]byte[] result,int size);
        static Lazy<Bridge> call=new Lazy<Bridge>(Load);
        static Bridge Load(){
            var asm=Assembly.GetExecutingAssembly();
            using(var sha=SHA256.Create())
            using(var data=asm.GetManifestResourceStream("PartyCore.dll")){
                string digest=BitConverter.ToString(sha.ComputeHash(data)).Replace("-","");
                string dir=Path.Combine(Folder,"lib",digest);
                Directory.CreateDirectory(dir);
                string file=Path.Combine(dir,"PartyCore.dll");
                if(!File.Exists(file)){
                    string tmp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".tmp");
                    using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){data.Position=0;data.CopyTo(f);}
                    File.Move(tmp,file);
                }
                using(var lockFile=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
                    if(BitConverter.ToString(sha.ComputeHash(lockFile)).Replace("-","")!=digest)throw new Problem("Копия модуля PartyCore повреждена. Очистите кэш PartyLink\\lib.");
                    var handle=LoadLibraryEx(file,IntPtr.Zero,0x800);
                    if(handle==IntPtr.Zero)throw new Problem("Модуль PartyCore не загрузился. Код Windows "+Marshal.GetLastWin32Error());
                    var proc=GetProcAddress(handle,"PartyCall");
                    if(proc==IntPtr.Zero)throw new Problem("Ошибка версии модуля PartyCore.");
                    return (Bridge)Marshal.GetDelegateForFunctionPointer(proc,typeof(Bridge));
                }
            }
        }
        static readonly object Gate=new object();
        static Listing Run(string cmd,string arg=""){
            lock(Gate){
                var data=new byte[1048576];
                int n=call.Value(Encoding.UTF8.GetBytes(cmd+"\0"),Encoding.UTF8.GetBytes(arg+"\0"),data,data.Length);
                if(n<=0||n>data.Length)throw new Problem("Ошибка модуля профилей при выполнении "+cmd+".");
                var reply=new JavaScriptSerializer().Deserialize<Listing>(Encoding.UTF8.GetString(data,0,n));
                if(reply.platform!="Epic Games")throw new Problem("Неверная платформа.");
                if(!String.IsNullOrEmpty(reply.error))throw new Problem(Explain(reply.error,cmd));
                return reply;
            }
        }
        static string Explain(string error,string op){
            switch(error){
                case "running":return "Закройте старый TcNo, включая значок в трее. Он блокирует общий список профилей.";
                case "locked":return "Профили защищены паролем. Эта версия не открывает заблокированное хранилище.";
                case "unsaved":return "Текущий аккаунт ещё не сохранён. Нажмите «Сохранить вход» перед сменой.";
                case "launcher":return "Не найден новый Epic Games Launcher. Проверьте установку лаунчера.";
                case "missing":return "Отсутствуют файлы профиля. Войдите в Epic и сохраните вход заново.";
                case "expired":return "Сохранённый вход неполный или устарел. Войдите в Epic вручную и сохраните профиль повторно.";
                case "login":return "Войдите в новый Epic Games Launcher и дождитесь появления библиотеки.";
                case "name":return "Метка уже занята или некорректна. Для обновления используйте прежнюю метку.";
                case "duplicate":return "Это имя или папка уже заняты. Выбери другое название.";
                case "edit":return "Не удалось изменить профиль. Проверь доступ к папке сохранённых входов.";
                case "rollback":return "Не удалось восстановить имя папки. Проверь хранилище перед переключением.";
                case "changed":return "Профиль изменился. Обнови список и повтори действие.";
                case "init":return "Не удалось открыть хранилище профилей в AppData.";
                case "access":return "Windows отказала в доступе. Проверьте, что Epic не запущен от имени администратора.";
                case "busy":return "Файлы заняты. Закройте второй переключатель и повторите.";
                default:return "Ошибка профиля ("+op+"). Проверьте сохранённый вход в новом Epic Games Launcher.";
            }
        }
        public static Account[] Parse(string raw){
            Listing data;
            try{data=new JavaScriptSerializer().Deserialize<Listing>(raw);}catch{throw new Problem("Повреждён список.");}
            return Validate(data);
        }
        static Account[] Validate(Listing data){
            if(data==null||data.platform!="Epic Games"||data.accounts==null)throw new Problem("Список Epic недоступен.");
            if(data.accounts.Any(a=>a==null||!ValidId(a.uniqueId)))throw new Problem("Неверный ID Epic Games.");
            return data.accounts.GroupBy(a=>a.uniqueId,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).ToArray();
        }
        static bool ValidId(string id)=>Regex.IsMatch(id??"",@"\A[a-fA-F0-9]{32}\z");
        public static Account[] List()=>Validate(Run("list"));
        public static void Edit(Account account,string name,bool remove){
            if(!ValidId(account.uniqueId))throw new Problem("Неизвестный профиль.");
            var arg=new JavaScriptSerializer().Serialize(new { ID=account.uniqueId, Old=account.displayName, Name=name });
            Run(remove?"remove":"rename",arg);
        }
        public static bool Active(Account a)=>String.Equals(Run("active").active,a.uniqueId,StringComparison.OrdinalIgnoreCase);
        public static void CheckGame(){
            if(Process.GetProcessesByName("FortniteClient-Win64-Shipping").Length>0)throw new Problem("Закройте Fortnite перед сменой профиля.");
        }
        static bool Running()=>Process.GetProcessesByName("EpicGamesLauncher").Length>0;
        static void EnsureOpen(){
            if(!Running()){Thread.Sleep(1800);if(!Running())Run("open");}
        }
        public static void StartLogin(){CheckGame();Run("new");EnsureOpen();}
        public static void Save(string name){
            CheckGame();
            if(String.IsNullOrWhiteSpace(name)||name.Length>60||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||name.EndsWith("."))throw new Problem("Введите корректную метку до 60 символов.");
            Run("save",name);
        }
        public static void Switch(Account a,CancellationToken cancel){
            if(!ValidId(a.uniqueId))throw new Problem("Неизвестный профиль.");
            CheckGame();cancel.ThrowIfCancellationRequested();
            Run("switch",a.uniqueId);
            EnsureOpen();
            int stable=0;
            var watch=Stopwatch.StartNew();
            while(watch.Elapsed.TotalSeconds<65){
                cancel.ThrowIfCancellationRequested();
                if(Running()&&Active(a)){
                    if(++stable>=3)return;
                }else stable=0;
                cancel.WaitHandle.WaitOne(900);
            }
            throw new Problem("Epic не подтвердил вход в выбранный профиль. Войдите в лаунчере и нажмите «Сохранить вход».");
        }
    }
}
