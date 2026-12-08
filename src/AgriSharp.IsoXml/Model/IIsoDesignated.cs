namespace AgriSharp.IsoXml.Model;

/// <summary>
/// An ISOXML element that has a designator, the name a user sees, e.g. a farm, task, device or product. On some
/// elements the designator is required (<c>FRM.B</c>), and on others optional (<c>TSK.B</c>). Customers and workers
/// have a last and a first name instead, and do not implement this interface.
/// </summary>
public interface IIsoDesignated
{
    /// <summary>
    /// The designator, or <see langword="null"/> if an element on which it is optional has none. A required designator
    /// that the file lacks, or that has not been set yet, is empty.
    /// </summary>
    string? Designator { get; }
}
