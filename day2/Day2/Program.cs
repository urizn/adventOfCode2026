const string ring = "roygbv";

static long Distance(string input)
{
    var pos = 0; 
    long total = 0;
    foreach (var c in input)
    {
        var target = ring.IndexOf(c);
        if (target < 0) continue; 
        
        var steps = (target - pos + ring.Length - 1) % ring.Length + 1;
        total += steps;
        pos = target;
    }
    return total;
}

Console.WriteLine($"example obbvb: {Distance("obbvb")}");

using var stream = typeof(Program).Assembly.GetManifestResourceStream("input.txt")!;
var input = new StreamReader(stream).ReadToEnd();
Console.WriteLine(Distance(input));

//sort the input string by distance backwards around the ring
//ex from r -> r = 6 and then r -> v = 5, v -> b = 5 
var sorted = string.Concat(input
    .Where(c => ring.Contains(c))
    .OrderBy(c => (ring.Length - ring.IndexOf(c)) % ring.Length));
Console.WriteLine($"sorted: {Distance(sorted)}");
