using System;

namespace Blissful
{
    public class SessionRecord
    {
        public DateTime RecordedAt { get; set; } = DateTime.Now;
        public int TotalPot { get; set; }
        public int StartingPot { get; set; }
        public int TakenInTrades { get; set; }
        public int KeptFromTrades { get; set; }
        public int PlayersPlayed { get; set; }
    }
}