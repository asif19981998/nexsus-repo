using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexus.Application.Services.Users;
using Nexus.Domain.Entities.Identity;

namespace Nexus.Infrastructure.Identity;

/// <summary>Tokens for <see cref="PasswordLinks"/>' first-password link. Identity's default provider expires all of its tokens together, after 30 minutes.</summary>
public sealed class FirstPasswordTokenProvider(
    IDataProtectionProvider protection, IOptions<FirstPasswordTokenOptions> options, ILogger<DataProtectorTokenProvider<User>> log)
    : DataProtectorTokenProvider<User>(protection, options, log);

public sealed class FirstPasswordTokenOptions : DataProtectionTokenProviderOptions
{
    public FirstPasswordTokenOptions()
    {
        Name = PasswordLinks.FirstPasswordProvider;
        TokenLifespan = PasswordLinks.FirstPasswordLifespan;
    }
}
