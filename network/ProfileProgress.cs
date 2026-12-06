using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using GoNuts.Progression;

namespace GoNuts.Rooms {
    public sealed class SquirrelProgress {
        public int value;
        public int[] ranks=Skills.Empty();
        public string[] matches=new string[0];
    }
    internal sealed class ProfileProgress {
        readonly string file;
        readonly JavaScriptSerializer json=new JavaScriptSerializer();
        internal SquirrelProgress State {get;private set;}
        internal ProfileProgress(string directory) {
            State=new SquirrelProgress();
            if(directory==null)return;
            file=Path.Combine(directory,"squirrel-progress.json");
            if(!File.Exists(file))return;
            string candidate=File.ReadAllText(file);
            var saved=json.Deserialize<SquirrelProgress>(candidate);
            if(saved==null||!Skills.Valid(saved.value,saved.ranks)||saved.matches==null)
                throw new InvalidDataException("Squirrel progress could not be read. The save file was kept.");
            State=saved;
        }
        void Save(SquirrelProgress next) {
            if(file!=null) {
                string temp=file+".new";
                File.WriteAllText(temp,json.Serialize(next),new UTF8Encoding(false));
                if(File.Exists(file))File.Replace(temp,file,file+".bak");
                else File.Move(temp,file);
            }
            State=next;
        }
        internal bool Award(string match,int banked) {
            Guid id;
            if(banked<=0||State.value>=Skills.PointLimit*Skills.ValuePerPoint||!Guid.TryParseExact(match,"N",out id)||
                State.matches.Contains(match,StringComparer.Ordinal))return false;
            Save(new SquirrelProgress{value=State.value+Math.Min(banked,Skills.PointLimit*Skills.ValuePerPoint-State.value),
                ranks=State.ranks,matches=State.matches.Concat(new[]{match}).ToArray()});
            return true;
        }
        internal void Rank(int node,int delta) {
            if(node<0||node>=Skills.Tree.Length||(delta!=1&&delta!=-1))return;
            var ranks=(int[])State.ranks.Clone();
            ranks[node]+=delta;
            if(!Skills.Valid(State.value,ranks))return;
            Save(new SquirrelProgress{value=State.value,ranks=ranks,matches=State.matches});
        }
    }
}
