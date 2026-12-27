using Microsoft.EntityFrameworkCore;
using Nexus.Application.Data;
using Nexus.Domain.Entities.Exchange;

namespace Nexus.Infrastructure.Repositories;

public class ExchangeProposalRepository(NexusDbContext ctx) : BaseRepository<ExchangeProposal>(ctx), IExchangeProposalRepository
{
    public Task<List<ExchangeProposal>> ListAsync(long? institutionId) =>
        Set.AsNoTracking().Include(p => p.Institution).Where(p => institutionId == null || p.InstitutionId == institutionId)
            .OrderByDescending(p => p.SentAt).ThenByDescending(p => p.Id).ToListAsync();

    public Task<ExchangeProposal?> GetWithInstitutionAsync(long id) =>
        Set.Include(p => p.Institution).FirstOrDefaultAsync(p => p.Id == id);
}
