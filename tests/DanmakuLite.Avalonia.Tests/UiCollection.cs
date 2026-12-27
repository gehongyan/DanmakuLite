namespace DanmakuLite.Desktop.Tests;

[CollectionDefinition(nameof(UiCollection), DisableParallelization = true)]
public sealed class UiCollection : ICollectionFixture<UiHost>;
