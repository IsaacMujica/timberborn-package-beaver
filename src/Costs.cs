using System.Diagnostics;

namespace BeaverKit
{
    /// <summary>
    /// How long our own work takes in each frame, by part. Nobody is timed until somebody measures, and then only a few times in each frame, so it hardly
    /// adds to what it measures. It doesn't see what the game does because of us: the model of a cup is drawn by the game, a pose is played by it.
    /// </summary>
    internal static class Costs
    {
        /// <summary>Meetings are looked for while moments are, so they are in the time of Moments too.</summary>
        internal const int Moments = 0, Meetings = 1, Poses = 2, Things = 3, Places = 4, Carts = 5, Bodies = 6, Hats = 7;

        internal static readonly string[] Names = { "moments", "meetings", "poses", "things", "places", "carts", "bodies", "hats" };

        private static readonly long[] Ticks = new long[Names.Length];

        private static bool _on;

        /// <summary>Beavers looked at, places of walkers compared, and how many walkers were on the screen when it was last asked.</summary>
        internal static long Looked, Compared;

        internal static int Walkers;

        internal static void Measure(bool on)
        {
            System.Array.Clear(Ticks, 0, Ticks.Length);
            (Looked, Compared, Walkers) = (0, 0, 0);
            _on = on;
        }

        internal static double Seconds(int part) => Ticks[part] / (double)Stopwatch.Frequency;

        /// <summary>For End. 0 while nobody measures.</summary>
        internal static long Begin() => _on ? Stopwatch.GetTimestamp() : 0;

        internal static void End(int part, long since)
        {
            if (since != 0) Ticks[part] += Stopwatch.GetTimestamp() - since;
        }
    }
}
