using System.Collections.Generic;

namespace Blissful
{
    public class BountyRecord
    {
        public string PlayerName { get; set; } = string.Empty;
        public int Tickets { get; set; }
        public List<string> Rolls { get; set; } = new List<string>();
        public bool HasWon { get; set; } = false;
    }
}