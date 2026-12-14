using Banderas.Domain.Exceptions;
using Banderas.Domain.Ports;
using Banderas.Domain.ValueObjects;

namespace Banderas.Domain.Entities;

/// <summary>
/// A Flag defined once for its whole Project (ADR-0001): the immutable Flag Key, the Flag Name,
/// description, tags, the ordered Variation menu, the salt and the archived state. It owns one
/// <see cref="EnvironmentConfig"/> per Environment of its Project.
/// </summary>
/// <remarks>
/// The first Variation in the menu is the safe default: every new config starts off and serves it.
/// </remarks>
public sealed class FlagDefinition
{
    private readonly List<EnvironmentConfig> _configs = [];

    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid ProjectId { get; private set; }

    /// <summary>The permanent Flag Key, unique in the Project and never reused (<see cref="FlagKey"/>).</summary>
    public string Key { get; private set; }

    /// <summary>Free display text, 1–200 characters, not unique.</summary>
    public string Name { get; private set; }

    public string? Description { get; private set; }
    public IReadOnlyList<string> Tags { get; private set; } = [];

    /// <summary>The ordered Variation menu. The first entry is the safe default.</summary>
    public IReadOnlyList<Variation> Variations { get; private set; } = [];

    /// <summary>Server-generated, immutable bucketing salt (<see cref="FlagSalt"/>).</summary>
    public string Salt { get; private set; }

    public bool IsArchived { get; private set; }
    public DateTime? ArchivedAt { get; private set; }
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; private set; } = DateTime.UtcNow;

    /// <summary>Optimistic-concurrency token (Postgres <c>xmin</c>).</summary>
    public uint Version { get; private set; }

    /// <summary>The Flag's config in each Environment.</summary>
    public IReadOnlyList<EnvironmentConfig> Configs => _configs;

    /// <summary>
    /// Defines a Flag and gives it a default config (see <see cref="AddDefaultConfig"/>) in each of
    /// <paramref name="environments"/>, which should be every Environment of <paramref name="project"/>.
    /// </summary>
    /// <param name="project">The Project the Flag belongs to.</param>
    /// <param name="key">Matches <see cref="FlagKey.Pattern"/>.</param>
    /// <param name="name">Already cleaned by the caller; 1–200 characters.</param>
    /// <param name="variations">The menu: 1–20 entries, one kind, unique keys and values.</param>
    /// <param name="environments">The Project's Environments.</param>
    /// <param name="description">
    /// Already cleaned and normalized by the caller (<see cref="FlagDescription"/>), or <see langword="null"/>.
    /// </param>
    /// <param name="tags">Already cleaned and normalized by the caller (<see cref="FlagTags"/>).</param>
    /// <exception cref="BanderasValidationException">The Key, Name, description or tags are invalid.</exception>
    /// <exception cref="FlagDomainException">The menu breaks an invariant, or an Environment is invalid.</exception>
    public FlagDefinition(
        Project project,
        string key,
        string name,
        IReadOnlyList<Variation> variations,
        IEnumerable<Environment> environments,
        string? description = null,
        IReadOnlyList<string>? tags = null
    )
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(environments);

        if (!FlagKey.IsValid(key))
        {
            throw new BanderasValidationException(
                $"Flag Key '{key}' is invalid. It must match {FlagKey.Pattern}."
            );
        }

        VariationMenu.EnsureValid(variations);

        ProjectId = project.Id;
        Key = key;
        Name = RequireValidName(name);
        Variations = [.. variations];
        Description = RequireValidDescription(description);
        Tags = RequireValidTags(tags ?? []);
        Salt = FlagSalt.Generate();

        foreach (Environment environment in environments)
        {
            AddDefaultConfig(environment);
        }
    }

    private FlagDefinition() // EF Core target
    {
        Key = string.Empty;
        Name = string.Empty;
        Salt = string.Empty;
    }

    /// <summary>
    /// Adds this Flag's config in a new <paramref name="environment"/>: off, with the first Variation as
    /// the Off Variation and a <c>rules</c> rollout whose Fallthrough serves it.
    /// </summary>
    /// <exception cref="FlagDomainException">
    /// The Flag is archived, the Environment belongs to another Project, or the Flag already has a config there.
    /// </exception>
    public EnvironmentConfig AddDefaultConfig(Environment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        EnsureNotArchived();

        if (environment.ProjectId != ProjectId)
        {
            throw new FlagDomainException(
                $"Environment '{environment.Key}' belongs to another Project than Flag '{Key}'."
            );
        }

        if (_configs.Exists(c => c.EnvironmentId == environment.Id))
        {
            throw new FlagDomainException(
                $"Flag '{Key}' already has a config in Environment '{environment.Key}'."
            );
        }

        EnvironmentConfig config = new(Id, environment.Id, Variations[0].Key);
        _configs.Add(config);
        return config;
    }

    /// <summary>
    /// This Flag's config in <paramref name="environment"/>, or <see langword="null"/> when it has none.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The missing-config policy.</b> Configs are eager: a live Flag gets one in every Environment of its
    /// Project when either is created, so a missing config is a broken invariant (corrupted data), never a
    /// state a request can reach. Callers use <see cref="GetConfig"/>, which treats it as one (HTTP 500).
    /// </para>
    /// <para>
    /// Only evaluation calls this directly: it fails closed instead (Reason Error), because the Flag's
    /// callers must always get an answer they can fall back from.
    /// </para>
    /// </remarks>
    public EnvironmentConfig? FindConfig(Environment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        return _configs.Find(c => c.EnvironmentId == environment.Id);
    }

    /// <summary>
    /// This Flag's config in <paramref name="environment"/>. A missing one is a broken invariant (see
    /// <see cref="FindConfig"/> for the policy).
    /// </summary>
    /// <exception cref="InvalidOperationException">The Flag has no config in the Environment.</exception>
    public EnvironmentConfig GetConfig(Environment environment) =>
        FindConfig(environment)
        ?? throw new InvalidOperationException(
            $"Flag '{Key}' has no config in Environment '{environment.Key}'. Configs are eager, so "
                + "the data is corrupted."
        );

    /// <summary>
    /// Replaces the Flag's config in <paramref name="environment"/>: on/off, the Off Variation and the
    /// rollout. Every other Environment is left as it is, and the definition's <see cref="UpdatedAt"/> doesn't
    /// change.
    /// </summary>
    /// <param name="environment">An Environment the Flag has a config in.</param>
    /// <param name="isOn">Whether the Flag is on in this Environment.</param>
    /// <param name="offVariation">A Variation key in the menu (exact, case-sensitive).</param>
    /// <param name="rollout">
    /// The rollout document. The Domain can't parse it: the caller has already validated it with the engine,
    /// including that every Variation it serves is in the menu.
    /// </param>
    /// <exception cref="BanderasValidationException">The Off Variation isn't in the menu, or the rollout is blank.</exception>
    /// <exception cref="FlagDomainException">The Flag is archived.</exception>
    /// <exception cref="InvalidOperationException">The Flag has no config in the Environment (see <see cref="FindConfig"/>).</exception>
    public void Configure(Environment environment, bool isOn, string offVariation, string rollout)
    {
        ArgumentNullException.ThrowIfNull(environment);
        EnsureNotArchived();

        EnvironmentConfig config = GetConfig(environment);

        if (!Variations.Any(v => string.Equals(v.Key, offVariation, StringComparison.Ordinal)))
        {
            throw new BanderasValidationException(
                $"The Off Variation '{offVariation}' isn't in Flag '{Key}''s menu."
            );
        }

        if (string.IsNullOrWhiteSpace(rollout))
        {
            throw new BanderasValidationException("The rollout is missing.");
        }

        config.Replace(isOn, offVariation, rollout);
    }

    /// <summary>
    /// Replaces the definition: Name, description, tags and Variations. The Key and salt never change, so a
    /// rename leaves every user's Bucket where it was. Configs are left as they are, so the new menu must
    /// still hold every Variation key they use: each config's Off Variation, and every Variation its rollout
    /// serves, as <paramref name="variationReader"/> reads them.
    /// </summary>
    /// <param name="name">Already cleaned by the caller; 1–200 characters.</param>
    /// <param name="description">
    /// Already cleaned and normalized by the caller (<see cref="FlagDescription"/>), or <see langword="null"/>.
    /// </param>
    /// <param name="tags">Already cleaned and normalized by the caller (<see cref="FlagTags"/>).</param>
    /// <param name="variations">The new menu: 1–20 entries, one kind, unique keys and values.</param>
    /// <param name="environments">The Project's Environments, in order, to name and order them in errors.</param>
    /// <param name="variationReader">Reads which Variations each stored rollout serves (the engine, through a port).</param>
    /// <exception cref="BanderasValidationException">The Name, description or tags are invalid.</exception>
    /// <exception cref="VariationInUseException">
    /// A config uses a Variation key the new menu removes. Its uses are ordered by Environment (the order of
    /// <paramref name="environments"/>), then field: the Off Variation first, then the rollout's fields in the
    /// reader's order.
    /// </exception>
    /// <exception cref="InvalidOperationException">A stored rollout doesn't parse (see <see cref="IVariationReader"/>).</exception>
    /// <exception cref="FlagDomainException">
    /// The Flag is archived, the menu breaks an invariant, or the kind changes while a config is on.
    /// </exception>
    public void UpdateDefinition(
        string name,
        string? description,
        IReadOnlyList<string> tags,
        IReadOnlyList<Variation> variations,
        IEnumerable<Environment> environments,
        IVariationReader variationReader
    )
    {
        ArgumentNullException.ThrowIfNull(tags);
        ArgumentNullException.ThrowIfNull(environments);
        ArgumentNullException.ThrowIfNull(variationReader);
        EnsureNotArchived();

        string validName = RequireValidName(name);
        string? validDescription = RequireValidDescription(description);
        IReadOnlyList<string> validTags = RequireValidTags(tags);
        VariationMenu.EnsureValid(variations);

        List<Environment> environmentOrder = [.. environments];
        Dictionary<Guid, string> environmentKeys = environmentOrder.ToDictionary(
            e => e.Id,
            e => e.Key
        );
        string EnvironmentKey(EnvironmentConfig config) =>
            environmentKeys.GetValueOrDefault(
                config.EnvironmentId,
                config.EnvironmentId.ToString()
            );
        int EnvironmentPosition(EnvironmentConfig config)
        {
            int position = environmentOrder.FindIndex(e => e.Id == config.EnvironmentId);
            return position < 0 ? int.MaxValue : position;
        }

        HashSet<string> keptKeys = new(variations.Select(v => v.Key), StringComparer.Ordinal);
        List<VariationUsage> inUse =
        [
            .. _configs
                .OrderBy(EnvironmentPosition) // Stable: configs of unknown Environments keep their order.
                .SelectMany(config =>
                    UsedVariations(config, variationReader)
                        .Where(use => !keptKeys.Contains(use.Variation))
                        .Select(use => new VariationUsage(
                            EnvironmentKey(config),
                            use.Field,
                            use.Variation
                        ))
                ),
        ];
        if (inUse.Count > 0)
        {
            throw new VariationInUseException(Key, inUse);
        }

        // Code reading the Flag as one type must not suddenly get another while it is served.
        if (variations[0].Kind != Variations[0].Kind)
        {
            List<string> onIn = [.. _configs.Where(c => c.IsOn).Select(EnvironmentKey)];
            if (onIn.Count > 0)
            {
                throw new FlagDomainException(
                    $"Flag '{Key}' can't change its Variations from {Variations[0].Kind} to "
                        + $"{variations[0].Kind} while it is on in: {string.Join(", ", onIn)}. "
                        + "Turn it off there first."
                );
            }
        }

        Name = validName;
        Description = validDescription;
        Tags = validTags;
        Variations = [.. variations];
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// The uses, by the configs of <paramref name="environments"/>, of Variations whose kind or value
    /// <paramref name="variations"/> would change: the input to the production rule for definition updates
    /// (#148). A use counts whether the config is on or off, because an off config still serves its Off
    /// Variation. Keys the new menu removes aren't listed: removing a used key is
    /// <see cref="VariationInUseException"/>'s. Values compare exactly (ordinal), as <see cref="Variation"/>'s
    /// own equality does, so a reformatted Json value counts as changed.
    /// </summary>
    /// <param name="variations">The new menu, as it would be passed to <see cref="UpdateDefinition"/>.</param>
    /// <param name="environments">The Environments whose configs count, in the order uses are listed.</param>
    /// <param name="variationReader">Reads which Variations each stored rollout serves (the engine, through a port).</param>
    /// <returns>The uses, ordered by Environment, then field as <see cref="VariationInUseException"/> orders them.</returns>
    /// <exception cref="InvalidOperationException">A stored rollout doesn't parse (see <see cref="IVariationReader"/>).</exception>
    public IReadOnlyList<VariationUsage> ChangedVariationsUsedIn(
        IReadOnlyList<Variation> variations,
        IEnumerable<Environment> environments,
        IVariationReader variationReader
    )
    {
        ArgumentNullException.ThrowIfNull(variations);
        ArgumentNullException.ThrowIfNull(environments);
        ArgumentNullException.ThrowIfNull(variationReader);

        Dictionary<string, Variation> current = Variations.ToDictionary(
            v => v.Key,
            StringComparer.Ordinal
        );
        HashSet<string> changed = new(
            variations
                .Where(v => current.TryGetValue(v.Key, out Variation? old) && old != v)
                .Select(v => v.Key),
            StringComparer.Ordinal
        );
        if (changed.Count == 0)
        {
            return [];
        }

        return
        [
            .. environments.SelectMany(environment =>
                _configs
                    .Where(config => config.EnvironmentId == environment.Id)
                    .SelectMany(config => UsedVariations(config, variationReader))
                    .Where(use => changed.Contains(use.Variation))
                    .Select(use => new VariationUsage(environment.Key, use.Field, use.Variation))
            ),
        ];
    }

    /// <summary>
    /// The Variation keys a config uses, by field as the API names it: its Off Variation, then each one its
    /// rollout serves, in the reader's order.
    /// </summary>
    private static IEnumerable<VariationReference> UsedVariations(
        EnvironmentConfig config,
        IVariationReader variationReader
    ) =>
        [
            new VariationReference("offVariation", config.OffVariation),
            .. variationReader.ServedBy(config.Rollout),
        ];

    /// <summary>Retires the Flag in every Environment. Terminal: the Key stays taken.</summary>
    /// <exception cref="FlagDomainException">The Flag is already archived.</exception>
    public void Archive()
    {
        EnsureNotArchived();

        IsArchived = true;
        ArchivedAt = DateTime.UtcNow;
        UpdatedAt = ArchivedAt.Value;
    }

    /// <summary>
    /// The one check behind "an Archived Flag can't be changed". Every mutation calls it first; a caller
    /// that checks a change against the stored Flag before mutating (the configure operation) calls it
    /// earlier, so an Archived Flag answers 409 whatever the change.
    /// </summary>
    /// <exception cref="FlagDomainException">The Flag is archived.</exception>
    public void EnsureNotArchived()
    {
        if (IsArchived)
        {
            throw new FlagDomainException($"Flag '{Key}' is archived and cannot be modified.");
        }
    }

    private static string RequireValidName(string name)
    {
        if (!FlagName.IsValid(name))
        {
            throw new BanderasValidationException(
                $"Flag Name must be 1–{FlagName.MaxLength} characters and not blank."
            );
        }

        return name;
    }

    private static string? RequireValidDescription(string? description)
    {
        if (!FlagDescription.IsValid(description))
        {
            throw new BanderasValidationException(
                $"Description must be 1–{FlagDescription.MaxLength} characters and not blank, or absent."
            );
        }

        return description;
    }

    private static IReadOnlyList<string> RequireValidTags(IReadOnlyList<string> tags)
    {
        if (!FlagTags.IsValid(tags))
        {
            throw new BanderasValidationException(
                $"Tags must be at most {FlagTags.MaxCount} distinct tags of 1–{FlagTags.MaxLength} "
                    + "lowercase letters, numbers, hyphens or underscores."
            );
        }

        return [.. tags];
    }
}
