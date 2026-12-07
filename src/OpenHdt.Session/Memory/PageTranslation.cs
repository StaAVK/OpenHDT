namespace OpenHdt.Session.Memory;

/// <summary>Where a linear address lies; the translation holds within the page of <see cref="PageSize"/> bytes.</summary>
public readonly record struct PageTranslation(ulong Physical, ulong PageSize);
