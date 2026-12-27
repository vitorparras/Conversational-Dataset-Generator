namespace Core.Export.Writing;

/// <summary>Everything the files of the set are written from.</summary>
public sealed record DatasetContent
{
    /// <summary>The domain the campaign is of, which every measure declares.</summary>
    public required string Domain { get; init; }

    /// <summary>What may leave: nothing out of it is written, whatever the other lists bring.</summary>
    public required ExportSelection Selection { get; init; }
    public required IReadOnlyList<DatasetItem> Items { get; init; }
    public required IReadOnlyList<DatasetReading> Readings { get; init; }
    public required IReadOnlyList<DatasetResolution> Resolutions { get; init; }
    public required DatasetCampaign Campaign { get; init; }
    public required DatasetTaxonomy Taxonomy { get; init; }

    /// <summary>The spans of support a new text left behind, which no reading brings.</summary>
    public required int StaleSupports { get; init; }

    /// <summary>The readings of a whole material of which nothing leaves, which are not among the ones given.</summary>
    public required int WholeReadingsLeftOut { get; init; }

    /// <summary>The legal basis the installation declares, in one line, printed in the sheet as it comes.</summary>
    public required string LegalBasis { get; init; }

    /// <summary>The whole days every moment is moved by, which no file says.</summary>
    public required int ShiftDays { get; init; }

    /// <summary>What a log may show: neither the shift nor any text.</summary>
    public override string ToString() => $"DatasetContent {{ Domain = {Domain}, Items = {Items.Count}, Readings = {Readings.Count} }}";
}
