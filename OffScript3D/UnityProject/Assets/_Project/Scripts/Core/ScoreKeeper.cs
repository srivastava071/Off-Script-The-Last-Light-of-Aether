using System.Collections.Generic;
using System.Linq;
using OffScript.Story;
using UnityEngine;

namespace OffScript.Core
{
    /// <summary>
    /// Score and stars for a finished run, and the best scores (saved on this computer).
    /// Points: the ending (The Light Returns 500, An Unexpected Route 400, A Costly Victory 300, The Last Storm 0),
    /// 50 per objective done, and on a success one point per second left before the ten-minute storm.
    /// Stars: one for lighting the beacon, one for all four objectives, one for finishing with three minutes to spare.
    /// </summary>
    public static class ScoreKeeper
    {
        public struct Result
        {
            public int Score, Stars, EndingPoints, ObjectivePoints, TimePoints, ObjectivesDone, ObjectivesTotal, SecondsLeft, Best;
            public bool Success, NewBest;
        }

        public const float SpareSeconds = 180f;

        public static Result Compute(StoryDirector d)
        {
            var r = new Result();
            r.Success = d.Ending != Ending.LastStorm && d.Ending != Ending.None;
            r.EndingPoints = d.Ending switch
            {
                Ending.LightReturns => 500,
                Ending.UnexpectedRoute => 400,
                Ending.CostlyVictory => 300,
                _ => 0,
            };
            r.ObjectivesTotal = d.Objectives.Count;
            r.ObjectivesDone = d.Objectives.Count(o => o.Done == true);
            r.ObjectivePoints = 50 * r.ObjectivesDone;
            r.SecondsLeft = Mathf.Max(0, Mathf.FloorToInt(StoryTiming.Deadline - d.Now));
            r.TimePoints = r.Success ? r.SecondsLeft : 0;
            r.Score = r.EndingPoints + r.ObjectivePoints + r.TimePoints;
            if (r.Success)
            {
                r.Stars = 1;
                if (r.ObjectivesDone == r.ObjectivesTotal) r.Stars++;
                if (r.SecondsLeft >= SpareSeconds) r.Stars++;
            }
            return r;
        }

        [System.Serializable] class Entry { public int score; public int stars; public string ending; public string mode; public string who; public string date; }
        [System.Serializable] class Table { public List<Entry> entries = new List<Entry>(); }

        const string Key = "bestScores";

        static Table Load()
        {
            try { return JsonUtility.FromJson<Table>(PlayerPrefs.GetString(Key, "")) ?? new Table(); }
            catch { return new Table(); }
        }

        /// <summary>Best score so far in this mode ("watch" / "game"), or 0.</summary>
        public static int BestFor(string mode) => Load().entries.Where(e => e.mode == mode).Select(e => e.score).DefaultIfEmpty(0).Max();

        /// <summary>The top scores in this mode, best first.</summary>
        public static IEnumerable<(int score, int stars, string ending, string who, string date)> Top(string mode, int n = 5) =>
            Load().entries.Where(e => e.mode == mode).OrderByDescending(e => e.score).Take(n).Select(e => (e.score, e.stars, e.ending, e.who, e.date));

        /// <summary>Score this run, add it to the best scores, and say whether it beat the old best.</summary>
        public static Result Record(StoryDirector d, string mode, string who)
        {
            var r = Compute(d);
            int before = BestFor(mode);
            r.NewBest = r.Score > before && r.Score > 0;
            r.Best = Mathf.Max(before, r.Score);
            var t = Load();
            t.entries.Add(new Entry { score = r.Score, stars = r.Stars, ending = d.EndingTitle ?? d.Ending.ToString(), mode = mode, who = who ?? "",
                                      date = System.DateTime.Now.ToString("d MMM yyyy") });
            // keep the ten best of each mode
            t.entries = t.entries.GroupBy(e => e.mode).SelectMany(g => g.OrderByDescending(e => e.score).Take(10)).ToList();
            if (!Application.isBatchMode)   // test and evaluation runs don't count as anyone's best score
            {
                PlayerPrefs.SetString(Key, JsonUtility.ToJson(t));
                PlayerPrefs.Save();
            }
            return r;
        }
    }
}
