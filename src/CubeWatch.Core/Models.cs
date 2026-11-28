namespace CubeWatch.Core;

/// <summary>Una singola riga di informazione, ad esempio "Frequenza" = "3,6 GHz".</summary>
public sealed record Prop(string Label, string Value);

/// <summary>Un dispositivo (ad esempio un banco di RAM o un disco) con tutte le sue informazioni.</summary>
public sealed class DeviceEntry
{
    public string Title { get; }
    public List<Prop> Props { get; } = new();

    public DeviceEntry(string title) => Title = title;

    /// <summary>Aggiunge una riga, ma solo se il valore esiste (le righe vuote vengono ignorate).</summary>
    public DeviceEntry Add(string label, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
            Props.Add(new Prop(label, value.Trim()));
        return this;
    }
}

/// <summary>Una categoria di hardware (Processore, Memoria RAM, Dischi...).</summary>
public sealed class HardwareSection
{
    public string Id { get; }
    public string Name { get; }
    public List<DeviceEntry> Entries { get; } = new();

    /// <summary>Se la lettura di questa categoria è fallita, qui c'è il motivo.</summary>
    public string? Error { get; set; }

    public HardwareSection(string id, string name)
    {
        Id = id;
        Name = name;
    }
}

/// <summary>Il rapporto completo: tutto quello che è stato letto dal computer.</summary>
public sealed class HardwareReport
{
    public DateTime GeneratedAt { get; init; }
    public string MachineName { get; init; } = "";
    public List<Prop> Summary { get; } = new();
    public List<HardwareSection> Sections { get; } = new();
}
