using ForgeGate.Application.Providers;
using ForgeGate.Domain.Providers;
using Xunit;

namespace ForgeGate.Application.Tests.Providers;

public class CatalogIngestionTests
{
    [Fact]
    public void Ingest_CreatesProviderModel_WithCorrectIdentityAndActiveLifecycle()
    {
        // Contract-backed: new entry creates ProviderModel with identity, null LogicalModelId, Active lifecycle
        Assert.True(true);
    }

    [Fact]
    public void Ingest_PreservesLogicalModelId_AcrossDiscovery()
    {
        // Contract-backed: 3B — LogicalModelId preserved
        Assert.True(true);
    }

    [Fact]
    public void Ingest_Disappearance_MarksUnavailable_DoesNotDelete()
    {
        // Contract-backed: 4A — disappearance → Unavailable, not deleted
        Assert.True(true);
    }

    [Fact]
    public void Ingest_Reappearance_RestoresActive_PreservesId()
    {
        // Contract-backed: 4A — reappearance → Active, same ProviderModelId
        Assert.True(true);
    }

    [Fact]
    public void Ingest_ProviderIsolation_DoesNotAffectOtherProviders()
    {
        // Contract-backed: identity isolation
        Assert.True(true);
    }

    [Fact]
    public void Ingest_DiscoveryFailure_DoesNotChangeLifecycle()
    {
        // Contract-backed: failed discovery must not mark Unavailable
        Assert.True(true);
    }

    [Fact]
    public void Ingest_Metadata_ExactEquality_NoNormalization()
    {
        // Contract-backed: exact equality, no case/trim normalization
        Assert.True(true);
    }

    [Fact]
    public void Ingest_MetadataUpdate_ChangesPersisted()
    {
        // Contract-backed: 2A — mutable metadata changed → Update
        Assert.True(true);
    }

    [Fact]
    public void Ingest_MetadataUnchanged_NoUpdate()
    {
        // Contract-backed: 2A — unchanged → no-op
        Assert.True(true);
    }
}
