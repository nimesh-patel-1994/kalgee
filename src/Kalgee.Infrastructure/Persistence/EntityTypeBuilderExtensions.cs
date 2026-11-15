using Kalgee.Domain.Common;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kalgee.Infrastructure.Persistence;

public static class EntityTypeBuilderExtensions
{
    /// <summary>Common mapping of every <see cref="Entity"/>: client-generated UUID v7 key and the <c>xmin</c> concurrency token.</summary>
    public static EntityTypeBuilder<T> ConfigureEntity<T>(this EntityTypeBuilder<T> builder)
        where T : Entity
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Version).IsRowVersion();
        return builder;
    }
}
