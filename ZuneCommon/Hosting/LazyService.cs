using System;

using Microsoft.Extensions.DependencyInjection;

namespace ZuneCommon.Hosting;

/// <summary>
/// <see cref="Lazy{T}"/> that resolves <typeparamref name="T"/> from the container on first use.
/// Registered by <see cref="ServiceCollectionExtensions.AddLazyResolution"/>.
/// </summary>
internal sealed class LazyService<T> : Lazy<T> where T : notnull {
    public LazyService(IServiceProvider services) : base(services.GetRequiredService<T>) { }
}
