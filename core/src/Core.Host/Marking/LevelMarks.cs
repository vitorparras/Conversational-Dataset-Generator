using Core.Host.Screens;

namespace Core.Host.Marking;

/// <summary>What one load of the form marks at one level, the item or the whole material of it, each with a draft of its own.</summary>
internal sealed class LevelMarks
{
    private (MarkingForm.Marked? Marks, int Ends) showed;

    /// <summary>Whether the last sending of the draft was not kept, or is on its way; <see cref="Support"/> then stands in the place of the one of the draft.</summary>
    internal bool Unkept { get; set; }

    /// <summary>The support as it was last sent, or as the draft had it when the form was opened; none when there was none.</summary>
    internal string? Support { get; set; }

    /// <summary>What the page of the opening shows as marked, or sent last, which tells what it changes next; none until it is shown. Of a draft that ended since, nothing: what the page
    /// still marks is then all its own, and goes whole into the next draft.</summary>
    internal MarkingForm.Marked? Showed
    {
        get => showed.Marks is null || showed.Ends == Order.Ends ? showed.Marks : MarkingForm.Marked.Nothing;
        set => showed = (value, Order.Ends);
    }

    /// <summary>The order of the sendings of the draft of the level, the same for every form the person has of the item.</summary>
    internal DraftOrder Order { get; set; } = new();
}
