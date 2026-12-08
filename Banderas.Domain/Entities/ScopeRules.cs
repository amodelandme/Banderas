using Banderas.Domain.Exceptions;
using Banderas.Domain.ValueObjects;

namespace Banderas.Domain.Entities;

/// <summary>Guards shared by the Project and Environment constructors.</summary>
internal static class ScopeRules
{
    internal static string RequireValidKey(string key, string scope)
    {
        if (!ScopeKey.IsValid(key))
        {
            throw new BanderasValidationException(
                $"{scope} key '{key}' is invalid. It must match {ScopeKey.Pattern}."
            );
        }

        return key;
    }

    internal static string RequireValidName(string name, string scope)
    {
        if (!ScopeName.IsValid(name))
        {
            throw new BanderasValidationException(
                $"{scope} Name must be 1–{ScopeName.MaxLength} characters and not blank."
            );
        }

        return name;
    }
}
