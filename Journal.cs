using System; using System.IO; using System.Linq; using System.Text; using System.Security.Cryptography; namespace PartyLink {    static class Journal {
        static readonly string FileName=Path.Combine(Switcher.Folder,"attempts.log");
        public static string Key(Account a,string name){
            using(var sha=SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(a.uniqueId.ToLowerInvariant()+"\n"+name.Normalize().ToUpperInvariant())));
        }
        public static bool Seen(string key)=>File.Exists(FileName)&&File.ReadLines(FileName).Contains(key);
        public static void Record(string key){
            Directory.CreateDirectory(Switcher.Folder);
            File.AppendAllText(FileName,key+Environment.NewLine);
        }
    }
}

