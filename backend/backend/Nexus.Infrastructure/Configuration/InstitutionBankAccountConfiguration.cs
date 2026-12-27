using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.Domain.Entities.Setup;

namespace Nexus.Infrastructure.Configuration;

public class InstitutionBankAccountConfiguration : IEntityTypeConfiguration<InstitutionBankAccount>
{
    public void Configure(EntityTypeBuilder<InstitutionBankAccount> b)
    {
        b.ToTable("InstitutionBankAccounts");
        b.HasIndex(a => a.InstitutionId).IsUnique();
        b.HasOne(a => a.Institution).WithMany().HasForeignKey(a => a.InstitutionId).OnDelete(DeleteBehavior.Restrict);
        b.Property(a => a.AccountName).HasMaxLength(InstitutionBankAccount.MaxTextLength);
        b.Property(a => a.AccountNumber).HasMaxLength(20);
        b.Property(a => a.BankName).HasMaxLength(InstitutionBankAccount.MaxTextLength);
        b.Property(a => a.BranchName).HasMaxLength(InstitutionBankAccount.MaxTextLength);
        b.Property(a => a.RoutingNumber).HasMaxLength(9);
    }
}
