using System;
using System.Linq;

namespace Dormi.Application.Common;

/// <summary>
/// Shared classification for landlord identity vs. property ownership verification documents.
/// </summary>
public static class VerificationDocumentTypes
{
    public static readonly string[] PropertyTypes =
    {
        "PropertyCertificate",
        "SalesContract",
        "PowerOfAttorney"
    };

    public static bool IsPropertyDocument(string? documentType) =>
        !string.IsNullOrWhiteSpace(documentType) &&
        PropertyTypes.Contains(documentType.Trim(), StringComparer.OrdinalIgnoreCase);
}
