using System;
using System.Linq;

namespace GoNuts.Progression {
    internal sealed class Perk {
        internal readonly string Name, Description;
        internal readonly int Parent;
        internal Perk(string name,string description,int parent=-1) {Name=name; Description=description; Parent=parent;}
    }
    internal static class Skills {
        internal const int RankLimit=5, RankCost=4, PointLimit=100, ValuePerPoint=5;
        internal static readonly Perk[] Tree={
            new Perk("Cheek Pouch","Carry up to five nuts. Rank 5 extends your pickup reach."),
            new Perk("Trail Legs","Use 8% less stamina while sprinting per rank."),
            new Perk("River Runner","Use 8% less stamina while swimming per rank."),
            new Perk("Second Wind","Recover stamina 10% faster per rank.",1),
            new Perk("Winter Coat","Build up cold 10% more slowly per rank.",3),
        };
        internal static int[] Empty() {return new int[Tree.Length];}
        internal static int Points(int value) {return Math.Max(0,Math.Min(PointLimit,value/ValuePerPoint));}
        internal static int Spent(int[] ranks) {return ranks.Sum()*RankCost;}
        internal static bool Valid(int value,int[] ranks) {
            if(value<0||value>PointLimit*ValuePerPoint||ranks==null||ranks.Length!=Tree.Length||ranks.Any(r=>r<0||r>RankLimit))return false;
            for(int i=0;i<Tree.Length;i++)
                if(ranks[i]>0&&Tree[i].Parent>=0&&ranks[Tree[i].Parent]==0)return false;
            return Spent(ranks)<=Points(value);
        }
        internal static int Capacity(int[] ranks) {return Math.Min(5,1+ranks[0]);}
        internal static string Detail(int node,int rank) {
            switch(node) {
                case 0:return Math.Min(5,1+rank)+" mouth slots"+(rank==5?" and longer reach":"");
                case 1:case 2:return (rank*8)+"% less stamina drain";
                case 3:return "+"+(rank*10)+"% recovery";
                default:return (rank*10)+"% slower cold buildup";
            }
        }
    }
}
