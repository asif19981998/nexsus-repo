using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.Domain.Entities.Exchange;

namespace Nexus.Infrastructure.Configuration;

public class ExchangeProposalConfiguration : IEntityTypeConfiguration<ExchangeProposal>
{
    public void Configure(EntityTypeBuilder<ExchangeProposal> b)
    {
        b.ToTable("ExchangeProposals");
        b.HasIndex(p => p.InstitutionId);
        b.HasOne(p => p.Institution).WithMany().HasForeignKey(p => p.InstitutionId).OnDelete(DeleteBehavior.Restrict);

        // Two of an edit, a decision and a payment at the same moment: only the first save finds what it read.
        b.Property(p => p.Status).IsConcurrencyToken();
        b.Property(p => p.Revision).IsConcurrencyToken();

        b.Property(p => p.LecturerName).HasMaxLength(ExchangeProposal.MaxTextLength);
        b.Property(p => p.LecturerExpertise).HasMaxLength(ExchangeProposal.MaxTextLength);
        b.Property(p => p.LecturerCountry).HasMaxLength(ExchangeProposal.MaxTextLength);
        b.Property(p => p.CvStoredName).HasMaxLength(100);
        b.Property(p => p.CvFileName).HasMaxLength(255);
        b.Property(p => p.Topic).HasMaxLength(ExchangeProposal.MaxTextLength);
        b.Property(p => p.Outline).HasMaxLength(ExchangeProposal.MaxOutlineLength);
        b.Property(p => p.Purpose).HasMaxLength(ExchangeProposal.MaxNoteLength);
        b.Property(p => p.Audience).HasMaxLength(ExchangeProposal.MaxTextLength);
        b.Property(p => p.HoursPerClass).HasPrecision(4, 2);
        b.Property(p => p.Note).HasMaxLength(ExchangeProposal.MaxNoteLength);
        b.Property(p => p.DecidedByName).HasMaxLength(150);
        b.Property(p => p.PaidByName).HasMaxLength(150);
        b.ConfigurePaymentRecord();
        b.Property(p => p.RejectReason).HasMaxLength(ExchangeProposal.MaxNoteLength);
    }
}
