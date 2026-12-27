using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.Domain.Entities.Identity;

namespace Nexus.Infrastructure.Configuration;

public class PayoutAccountConfiguration : IEntityTypeConfiguration<PayoutAccount>
{
    public void Configure(EntityTypeBuilder<PayoutAccount> b)
    {
        b.ToTable("PayoutAccounts");
        b.HasIndex(p => p.UserId).IsUnique();
        b.HasOne(p => p.User).WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
        b.Property(p => p.AccountName).HasMaxLength(PayoutAccount.MaxNameLength).IsRequired();
        b.Property(p => p.AccountNumber).HasMaxLength(PayoutAccount.MaxNumberLength).IsRequired();
        b.Property(p => p.BankName).HasMaxLength(PayoutAccount.MaxNameLength);
        b.Property(p => p.BranchName).HasMaxLength(PayoutAccount.MaxNameLength);
        b.Property(p => p.RoutingNumber).HasMaxLength(9);
    }
}

public static class PaymentRecordConfiguration
{
    /// <summary>The columns every paid row keeps about where the money went (<see cref="IPaymentRecord"/>).</summary>
    public static void ConfigurePaymentRecord<T>(this EntityTypeBuilder<T> b) where T : class, IPaymentRecord
    {
        b.Property(x => x.ApprovedByName).HasMaxLength(150);
        b.Property(x => x.PaidVia).HasMaxLength(20);
        b.Property(x => x.PaidTo).HasMaxLength(IPaymentRecord.MaxPaidToLength);
        b.Property(x => x.PaidToMasked).HasMaxLength(IPaymentRecord.MaxPaidToLength);
        b.Property(x => x.TransactionRef).HasMaxLength(IPaymentRecord.MaxTransactionRefLength);
        b.Property(x => x.ProofStoredName).HasMaxLength(100);
        b.Property(x => x.ProofFileName).HasMaxLength(255);
        b.Property(x => x.ProofContentType).HasMaxLength(100);
    }
}
