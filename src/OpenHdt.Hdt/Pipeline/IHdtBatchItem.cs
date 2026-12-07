namespace OpenHdt.Hdt.Pipeline;

/// <summary>
/// Something that takes a place in an <see cref="HdtBatch"/>. Public because the link that runs the batch lives in
/// another assembly and goes through <see cref="HdtBatch.Items"/>; only the batch creates items.
/// </summary>
public interface IHdtBatchItem;
