using System;
using System.Collections.Generic;
using System.Linq;

namespace WellenEditor;

/// <summary>
/// Owns the open standalone <see cref="AudioDocument"/> collection, active document selection,
/// untitled numbering, independent clip-edit copies, and recovery tracking.
/// </summary>
internal sealed class DocumentSessionController
{
    public AudioDocument? ActiveDocument { get; set; }
    public List<AudioDocument> OpenDocuments { get; } = new();
    public int NextUntitledNumber { get; set; } = 1;
    public Dictionary<AudioDocument, AudioDocument> IndependentCopies { get; } = new();
    public Dictionary<AudioDocument, Guid> DocumentRecoveryIds { get; } = new();

    public string AllocateUntitledDisplayName(string prefix = "Untitled") =>
        $"{prefix} {NextUntitledNumber++}.wav";

    public void AddDocument(AudioDocument doc, bool activate = true)
    {
        ArgumentNullException.ThrowIfNull(doc);
        if (!OpenDocuments.Contains(doc))
            OpenDocuments.Add(doc);
        if (activate)
            ActiveDocument = doc;
    }

    public bool RemoveDocument(AudioDocument doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        IndependentCopies.Remove(doc);
        DocumentRecoveryIds.Remove(doc);
        var removed = OpenDocuments.Remove(doc);
        if (ReferenceEquals(ActiveDocument, doc))
            ActiveDocument = OpenDocuments.FirstOrDefault();
        return removed;
    }

    public IReadOnlyList<AudioDocument> GetIndependentDocuments(AudioDocument? clipWorkingDocument) =>
        OpenDocuments.Where(doc => !ReferenceEquals(doc, clipWorkingDocument)).ToArray();
}