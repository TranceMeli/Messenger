using System.Text.Json;
using Messenger.Domain.Groups;
using Messenger.Domain.Matching;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Messenger.Infrastructure.Persistence.Configurations;

public class MatchingResultConfiguration : IEntityTypeConfiguration<MatchingResult>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Configure(EntityTypeBuilder<MatchingResult> e)
    {
        e.HasKey(r => r.Id);
        e.Property(r => r.Mode).HasConversion<string>().HasMaxLength(20);

        // Gründe liegen als JSON in einer Spalte. Eine eigene Tabelle lohnt sich erst, wenn wir danach filtern müssten.
        var converter = new ValueConverter<List<MatchReason>, string>(
            reasons => JsonSerializer.Serialize(reasons, Json),
            json => JsonSerializer.Deserialize<List<MatchReason>>(json, Json) ?? new List<MatchReason>());
        // Ohne Comparer würde EF Änderungen an der Liste nicht erkennen.
        var comparer = new ValueComparer<List<MatchReason>>(
            (a, b) => JsonSerializer.Serialize(a, Json) == JsonSerializer.Serialize(b, Json),
            list => JsonSerializer.Serialize(list, Json).GetHashCode(),
            list => JsonSerializer.Deserialize<List<MatchReason>>(JsonSerializer.Serialize(list, Json), Json)!);
        e.Property(r => r.Reasons).HasConversion(converter, comparer).HasMaxLength(4000).IsRequired();

        e.HasIndex(r => new { r.UserId, r.CreatedAt });

        e.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        e.HasOne<Group>().WithMany().HasForeignKey(r => r.GroupId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
