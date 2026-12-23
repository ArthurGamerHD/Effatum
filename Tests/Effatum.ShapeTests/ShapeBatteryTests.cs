using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Xunit;

namespace Effatum.ShapeTests
{
    /// <summary>
    /// Every shape of the battery, built and pictured (out/), then held to its baseline (Baselines/): no more spikes,
    /// holes or pieces outside the shape than before (a hollow's wall grows into its hole, so some may lie outside),
    /// and no more than a little more overfill or underfill.
    /// </summary>
    public sealed class ShapeBatteryTests : IClassFixture<ShapeBatteryTests.Summary>
    {
        // Overfill and underfill may grow by this share of the baseline, or this many cells, whichever is more.
        const double FILL_SHARE = 0.05;
        const double FILL_CELLS = 1.0;

        static readonly JsonSerializerOptions Json = new JsonSerializerOptions { WriteIndented = true };

        readonly Summary _summary;

        public ShapeBatteryTests(Summary summary)
        {
            _summary = summary;
        }

        [Theory]
        [MemberData(nameof(ShapeCase.Battery), MemberType = typeof(ShapeCase))]
        public void HoldsToBaseline(string name)
        {
            ShapeCase shape = ShapeCase.Named(name);
            var run = new ShapeRun(shape.Spec);
            ShapeImages.Write(run, TestPaths.Output, shape.Name);
            ShapeMetrics now = run.Metrics;
            string path = Path.Combine(TestPaths.Baselines, shape.Name + ".json");
            ShapeMetrics before = File.Exists(path) ? JsonSerializer.Deserialize<ShapeMetrics>(File.ReadAllText(path)) : null;
            _summary.Add(shape.Name, run.Rules.GetType().Name, now, before);
            if (TestPaths.Updating)
            {
                Directory.CreateDirectory(TestPaths.Baselines);
                File.WriteAllText(path, JsonSerializer.Serialize(now, Json));
                return;
            }
            Assert.True(before != null, "No baseline for " + shape.Name + ": run with EFFATUM_UPDATE_BASELINES=1 to make one");
            var worse = new List<string>();
            if (now.Outside > before.Outside)
                worse.Add("pieces outside the shape " + before.Outside + " -> " + now.Outside);
            if (now.Spikes > before.Spikes)
                worse.Add("spikes " + before.Spikes + " -> " + now.Spikes);
            if (now.Holes > before.Holes)
                worse.Add("holes " + before.Holes + " -> " + now.Holes);
            if (now.Overfill > Allowed(before.Overfill))
                worse.Add("overfill " + before.Overfill + " -> " + now.Overfill + " cells");
            if (now.Underfill > Allowed(before.Underfill))
                worse.Add("underfill " + before.Underfill + " -> " + now.Underfill + " cells");
            Assert.True(worse.Count == 0, shape.Name + " got worse: " + string.Join(", ", worse) + " (see out/" +
                                          shape.Name + ".*.png)");
        }

        static double Allowed(double baseline) => baseline + Math.Max(FILL_CELLS, baseline * FILL_SHARE);

        /// <summary>Writes out/summary.md once the battery has run: every shape's measurements against its baseline.</summary>
        public sealed class Summary : IDisposable
        {
            readonly ConcurrentDictionary<string, string> _rows = new ConcurrentDictionary<string, string>();

            public void Add(string name, string rules, ShapeMetrics now, ShapeMetrics before)
            {
                string Cell(double value, double? old) =>
                    old == null || Math.Abs(old.Value - value) < 0.05 ? value.ToString("0.#") : old.Value.ToString("0.#") + " -> " + value.ToString("0.#");
                _rows[name] = "| " + name + " | " + rules + " | " + Cell(now.Blocks, before?.Blocks) + " | " +
                              Cell(now.Spikes, before?.Spikes) + " | " + Cell(now.Holes, before?.Holes) + " | " +
                              Cell(now.Outside, before?.Outside) + " | " + Cell(now.Overfill, before?.Overfill) + " | " +
                              Cell(now.Underfill, before?.Underfill) + " | " + now.Milliseconds + " |";
            }

            public void Dispose()
            {
                if (_rows.IsEmpty)
                    return;
                var text = new StringBuilder();
                text.AppendLine("| Shape | Rules | Blocks | Spikes | Holes | Outside | Overfill | Underfill | ms |");
                text.AppendLine("|---|---|---|---|---|---|---|---|---|");
                foreach (string row in _rows.OrderBy(r => r.Key).Select(r => r.Value))
                    text.AppendLine(row);
                Directory.CreateDirectory(TestPaths.Output);
                File.WriteAllText(Path.Combine(TestPaths.Output, "summary.md"), text.ToString());
            }
        }
    }
}
