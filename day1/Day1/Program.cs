using var stream = typeof(Program).Assembly.GetManifestResourceStream("input.txt")!;
using var reader = new StreamReader(stream);
var lines = reader.ReadToEnd().Split('\n');
//frequency map
var fmap = lines
    .Select(l => l.Trim())
    .Where(l => l.Length > 0)
    .GroupBy(l => l)
    .ToDictionary(g => g.Key, g => g.Count());

var top3 = fmap
    .OrderByDescending(kv => kv.Value)
    .ThenBy(kv => kv.Key)
    .Take(3);

var bottom3 = fmap
    .OrderBy(kv => kv.Value)
    .ThenBy(kv => kv.Key)
    .Take(3);

var top3product = top3.Aggregate(1L, (acc, kv) => acc * long.Parse(kv.Key));
Console.WriteLine($"top3 {top3product}");

var bottom3product = bottom3.Aggregate(1L, (acc, kv) => acc * long.Parse(kv.Key));
Console.WriteLine($"bottom3 {bottom3product}");