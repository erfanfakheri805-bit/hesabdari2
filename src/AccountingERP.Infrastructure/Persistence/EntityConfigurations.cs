using AccountingERP.Domain.Accounts;
using AccountingERP.Domain.Companies;
using AccountingERP.Domain.FiscalYears;
using AccountingERP.Domain.Journals;
using AccountingERP.Domain.Numbering;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace AccountingERP.Infrastructure.Persistence;

internal static class Converters
{
    /// <summary>DateTimeOffset stored as UTC ticks (INTEGER): sortable and comparable in SQLite.</summary>
    public static readonly ValueConverter<DateTimeOffset, long> UtcTicks = new(
        value => value.UtcTicks,
        ticks => new DateTimeOffset(ticks, TimeSpan.Zero));
}

public sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public void Configure(EntityTypeBuilder<Account> builder)
    {
        builder.ToTable("Accounts");
        builder.HasKey(account => account.Id);
        builder.Property(account => account.Id).ValueGeneratedNever();
        builder.Property(account => account.Code).HasMaxLength(20).IsRequired();
        builder.Property(account => account.Title).HasMaxLength(200).IsRequired();
        builder.Property(account => account.Level).HasConversion<string>().HasMaxLength(20);
        builder.Property(account => account.Nature).HasConversion<string>().HasMaxLength(20);
        builder.Property(account => account.NormalBalance).HasConversion<string>().HasMaxLength(10);
        builder.Property(account => account.CurrencyCode).HasMaxLength(3);
        builder.Property(account => account.Description).HasMaxLength(500);
        builder.Property(account => account.Version).IsConcurrencyToken();
        builder.Ignore(account => account.IsPostable);
        builder.HasIndex(account => new { account.CompanyId, account.Code }).IsUnique();
        builder.HasOne<Account>().WithMany().HasForeignKey(account => account.ParentId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class DetailAccountConfiguration : IEntityTypeConfiguration<DetailAccount>
{
    public void Configure(EntityTypeBuilder<DetailAccount> builder)
    {
        builder.ToTable("DetailAccounts");
        builder.HasKey(detail => detail.Id);
        builder.Property(detail => detail.Id).ValueGeneratedNever();
        builder.Property(detail => detail.Code).HasMaxLength(20).IsRequired();
        builder.Property(detail => detail.Title).HasMaxLength(200).IsRequired();
        builder.Property(detail => detail.Version).IsConcurrencyToken();
        builder.HasIndex(detail => new { detail.CompanyId, detail.Code }).IsUnique();
    }
}

public sealed class FiscalYearConfiguration : IEntityTypeConfiguration<FiscalYear>
{
    public void Configure(EntityTypeBuilder<FiscalYear> builder)
    {
        builder.ToTable("FiscalYears");
        builder.HasKey(year => year.Id);
        builder.Property(year => year.Id).ValueGeneratedNever();
        builder.Property(year => year.Title).HasMaxLength(200).IsRequired();
        builder.Property(year => year.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(year => year.Version).IsConcurrencyToken();
        builder.HasIndex(year => new { year.CompanyId, year.StartDate }).IsUnique();
        builder.HasMany(year => year.Periods)
            .WithOne()
            .HasForeignKey(period => period.FiscalYearId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(year => year.Periods)
            .HasField("_periods")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class FiscalPeriodConfiguration : IEntityTypeConfiguration<FiscalPeriod>
{
    public void Configure(EntityTypeBuilder<FiscalPeriod> builder)
    {
        builder.ToTable("FiscalPeriods");
        builder.HasKey(period => period.Id);
        builder.Property(period => period.Id).ValueGeneratedNever();
        builder.Property(period => period.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(period => period.Version).IsConcurrencyToken();
        builder.HasIndex(period => new { period.FiscalYearId, period.Number }).IsUnique();
    }
}

public sealed class JournalEntryConfiguration : IEntityTypeConfiguration<JournalEntry>
{
    public void Configure(EntityTypeBuilder<JournalEntry> builder)
    {
        var states = string.Join(",", Enum.GetNames<DocumentState>().Select(name => $"'{name}'"));
        var types = string.Join(",", Enum.GetNames<JournalEntryType>().Select(name => $"'{name}'"));

        builder.ToTable("JournalEntries", table =>
        {
            table.HasCheckConstraint("CK_JournalEntries_State", $"\"State\" IN ({states})");
            table.HasCheckConstraint("CK_JournalEntries_Type", $"\"Type\" IN ({types})");
            table.HasCheckConstraint("CK_JournalEntries_AmountDecimals", "\"AmountDecimals\" BETWEEN 0 AND 2");
        });

        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Id).ValueGeneratedNever();
        builder.Property(entry => entry.Description).HasMaxLength(1000).IsRequired();
        builder.Property(entry => entry.Reference).HasMaxLength(100);
        builder.Property(entry => entry.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(entry => entry.State).HasConversion<string>().HasMaxLength(20);
        builder.Property(entry => entry.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(entry => entry.ApprovedBy).HasMaxLength(100);
        builder.Property(entry => entry.PostedBy).HasMaxLength(100);
        builder.Property(entry => entry.CancelledBy).HasMaxLength(100);
        builder.Property(entry => entry.CancelReason).HasMaxLength(500);
        builder.Property(entry => entry.CreatedAt).HasConversion(Converters.UtcTicks);
        builder.Property(entry => entry.ApprovedAt).HasConversion(Converters.UtcTicks);
        builder.Property(entry => entry.PostedAt).HasConversion(Converters.UtcTicks);
        builder.Property(entry => entry.CancelledAt).HasConversion(Converters.UtcTicks);
        builder.Property(entry => entry.Version).IsConcurrencyToken();

        builder.Ignore(entry => entry.TotalDebitMinor);
        builder.Ignore(entry => entry.TotalCreditMinor);
        builder.Ignore(entry => entry.TotalDebit);
        builder.Ignore(entry => entry.TotalCredit);
        builder.Ignore(entry => entry.IsBalanced);

        // NULL numbers (drafts) never collide in SQLite unique indexes.
        builder.HasIndex(entry => new { entry.CompanyId, entry.FiscalYearId, entry.Number }).IsUnique();
        builder.HasIndex(entry => new { entry.FiscalYearId, entry.Date });

        builder.HasOne<FiscalYear>().WithMany().HasForeignKey(entry => entry.FiscalYearId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<JournalEntry>().WithMany().HasForeignKey(entry => entry.ReversalOfId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<JournalEntry>().WithMany().HasForeignKey(entry => entry.ReversedById).OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(entry => entry.Lines)
            .WithOne()
            .HasForeignKey(line => line.JournalEntryId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(entry => entry.Lines)
            .HasField("_lines")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class JournalLineConfiguration : IEntityTypeConfiguration<JournalLine>
{
    public void Configure(EntityTypeBuilder<JournalLine> builder)
    {
        builder.ToTable("JournalLines", table =>
        {
            table.HasCheckConstraint(
                "CK_JournalLines_Amounts",
                "\"DebitMinor\" >= 0 AND \"CreditMinor\" >= 0 AND ((\"DebitMinor\" = 0 AND \"CreditMinor\" > 0) OR (\"DebitMinor\" > 0 AND \"CreditMinor\" = 0))");
        });

        builder.HasKey(line => line.Id);
        builder.Property(line => line.Id).ValueGeneratedNever();
        builder.Property(line => line.Description).HasMaxLength(500);
        builder.Property(line => line.CurrencyCode).HasMaxLength(3);
        builder.Ignore(line => line.Debit);
        builder.Ignore(line => line.Credit);

        builder.HasIndex(line => new { line.JournalEntryId, line.LineNumber }).IsUnique();
        builder.HasIndex(line => new { line.AccountId, line.DetailAccountId });

        builder.HasOne<Account>().WithMany().HasForeignKey(line => line.AccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DetailAccount>().WithMany().HasForeignKey(line => line.DetailAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class NumberSequenceConfiguration : IEntityTypeConfiguration<NumberSequence>
{
    public void Configure(EntityTypeBuilder<NumberSequence> builder)
    {
        builder.ToTable("NumberSequences");
        builder.HasKey(sequence => sequence.Id);
        builder.Property(sequence => sequence.Id).ValueGeneratedNever();
        builder.Property(sequence => sequence.Key).HasMaxLength(50).IsRequired();
        builder.Property(sequence => sequence.Version).IsConcurrencyToken();
        builder.HasIndex(sequence => new { sequence.CompanyId, sequence.FiscalYearId, sequence.Key }).IsUnique();
    }
}

public sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("AuditEntries");
        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Id).ValueGeneratedNever();
        builder.Property(entry => entry.At).HasConversion(Converters.UtcTicks);
        builder.Property(entry => entry.User).HasMaxLength(100).IsRequired();
        builder.Property(entry => entry.Action).HasMaxLength(100).IsRequired();
        builder.Property(entry => entry.EntityType).HasMaxLength(100).IsRequired();
        builder.Property(entry => entry.EntityId).HasMaxLength(100).IsRequired();
        builder.Property(entry => entry.OldValue).HasMaxLength(4000);
        builder.Property(entry => entry.NewValue).HasMaxLength(4000);
        builder.HasIndex(entry => new { entry.EntityType, entry.EntityId });
        builder.HasIndex(entry => entry.At);
    }
}

public sealed class CompanyConfiguration : IEntityTypeConfiguration<Company>
{
    public void Configure(EntityTypeBuilder<Company> builder)
    {
        builder.ToTable("Companies");
        builder.HasKey(company => company.Id);
        builder.Property(company => company.Id).ValueGeneratedNever();
        builder.Property(company => company.Name).HasMaxLength(200).IsRequired();
        builder.Property(company => company.CreatedAt).HasConversion(Converters.UtcTicks);
        builder.Property(company => company.Version).IsConcurrencyToken();
    }
}
