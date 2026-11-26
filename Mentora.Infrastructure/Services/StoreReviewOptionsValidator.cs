using Mentora.Core.Options;
using Microsoft.Extensions.Options;

namespace Mentora.Infrastructure.Services;

/// <summary>Lot 14ter.1. Failure messages name the rule and never contain the review emails or the code.</summary>
public sealed class StoreReviewOptionsValidator : IValidateOptions<StoreReviewOptions>
{
    public ValidateOptionsResult Validate(string? name, StoreReviewOptions options)
    {
        var error = options.Validate();
        return error == null ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(error);
    }
}
