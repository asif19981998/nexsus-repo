using Nexus.Domain.Entities.Exchange;

namespace Nexus.Application.Data;

public interface IExchangeProposalRepository : IRepository<ExchangeProposal>
{
    /// <summary>With their institution, latest first (not tracked). <paramref name="institutionId"/>: only this institution's. Null: all.</summary>
    Task<List<ExchangeProposal>> ListAsync(long? institutionId);

    /// <summary>One with its institution, tracked for updates.</summary>
    Task<ExchangeProposal?> GetWithInstitutionAsync(long id);
}
