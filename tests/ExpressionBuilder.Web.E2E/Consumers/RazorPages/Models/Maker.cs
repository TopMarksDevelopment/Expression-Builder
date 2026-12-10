namespace Consumer.Models;

/// <summary>The second class the report builder can report on, so choosing a root changes what can be filtered.</summary>
public class Maker
{
    public string Name { get; set; } = "";

    public string Country { get; set; } = "";

    public static List<Maker> All { get; } =
    [
        new() { Name = "Alder", Country = "UK" },
        new() { Name = "Birch", Country = "France" },
        new() { Name = "Cedar", Country = "UK" },
        new() { Name = "Damson", Country = "Japan" },
        new() { Name = "Elm", Country = "UK" },
    ];
}
