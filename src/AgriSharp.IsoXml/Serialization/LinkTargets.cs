using System;
using System.Collections.Generic;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Serialization;

/// <summary>The element types a link (<c>LNK</c>) may refer to.</summary>
internal static class LinkTargets
{
    // The element types that a link (LNK.A) may refer to, as the attribute's pattern lists them: every element type
    // of the task data that has an ID attribute.
    internal static readonly HashSet<string> LinkableCodes = new(StringComparer.Ordinal)
    {
        "BSN", "CCG", "CCL", "CCT", "CLD", "CPC", "CTP", "CTR", "CVT", "DET", "DVC", "FRM",
        "GGP", "GPN", "LSG", "OTQ", "PDT", "PFD", "PGP", "PLN", "PNT", "TSK", "VPN", "WKR",
    };

    /// <summary>Whether a link may refer to elements with the type code.</summary>
    public static bool IsLinkable(string typeCode) => LinkableCodes.Contains(typeCode);

    /// <summary>Whether a reference to any element (<see cref="Ref{T}"/> of <see cref="IsoElement"/>) is to a type that a link may refer to.</summary>
    public static bool IsLinkable(Ref<IsoElement> reference) =>
        IsLinkable(reference.Target?.ElementCode ?? reference.Id!.Value.TypeCode);
}
