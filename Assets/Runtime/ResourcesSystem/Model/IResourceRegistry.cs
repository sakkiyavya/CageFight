/// <summary>Invalidates derived lookup tables after a registry's serialized mappings change.</summary>
public interface IResourceRegistry
{
    void InvalidateCache();
}
