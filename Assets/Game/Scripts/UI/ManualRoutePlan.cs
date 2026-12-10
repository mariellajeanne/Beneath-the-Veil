using System.Collections.Generic;
using BeneathTheVeil.Data;

namespace BeneathTheVeil.UI
{
    /// <summary>Manual sequence over earned edges only. Contains no world configuration or travel calls.</summary>
    public sealed class ManualRoutePlan
    {
        private readonly List<int> floors=new List<int>();
        public IReadOnlyList<int> Floors => floors.AsReadOnly();
        public int Position {get;private set;}
        public bool OffRoute {get;private set;}
        public bool Visible {get;set;}
        /// <summary>Planned from a floor other than the player's own: not tracked until the player reaches its start.</summary>
        public bool Hypothetical {get;private set;}
        public int Start => floors.Count>0?floors[0]:0;
        public int RemainingLegs => System.Math.Max(0,floors.Count-Position-1);
        public void Clear(int current) => Reset(current,current);
        /// <summary>Starts a new plan at <paramref name="start"/>; it is hypothetical unless that is the current floor.</summary>
        public void Reset(int start,int current) {floors.Clear();floors.Add(start);Position=0;OffRoute=false;Hypothetical=start!=current;}
        public bool Add(int destination,KnowledgeDatabase knowledge,int current)
        {
            if(floors.Count==0) Clear(current);
            if(knowledge.Value($"e:{floors[floors.Count-1]}:{destination}")!=true) return false;
            floors.Add(destination);return true;
        }
        public void Undo() {if(RemainingLegs>0) floors.RemoveAt(floors.Count-1);}
        public void Arrive(int from,int to)
        {
            // A hypothetical plan only begins tracking once the player stands on its starting floor.
            if(Hypothetical) {if(to==Start) Hypothetical=false;return;}
            if(floors.Count<2) {Clear(to);return;}
            if(!OffRoute && RemainingLegs>0 && floors[Position]==from && floors[Position+1]==to) Position++;
            else OffRoute=true;
        }
        public void CheckPosition(int current)
        {
            if(Hypothetical)
            {
                if(floors.Count==0) Clear(current);
                else if(Start==current) {Hypothetical=false;Position=0;OffRoute=false;}
                return;
            }
            if(floors.Count<2) {if(floors.Count==0 || floors[0]!=current) Clear(current);return;}
            if(floors[Position]!=current) OffRoute=true;
        }
    }
}
