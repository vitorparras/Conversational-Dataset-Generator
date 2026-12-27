namespace Core.Host.Submissions;

/// <summary>How far the submission that opened a batch went, as the screens tell it.</summary>
public enum SubmissionStanding
{
    /// <summary>The submission ended, or the batch waits for none.</summary>
    Ended,

    /// <summary>The material is still being written, or it cannot be told yet that it is not.</summary>
    Recording,

    /// <summary>The submission stopped in the middle and nobody goes on with it: the batch holds part of the material.</summary>
    Interrupted,
}
