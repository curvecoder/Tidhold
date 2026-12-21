namespace Tidhold.Server.Settings;

/// <summary>Who may change a setting from the administration (ADR 0037).</summary>
internal enum SettingLevel
{
    /// <summary>Changed from the administration like any value.</summary>
    Plain,

    /// <summary>Changed from the administration once the administrator has typed their password and second factor again.</summary>
    Sensitive,

    /// <summary>Changed in the settings file only.</summary>
    FileOnly,
}

/// <summary>Why a setting is kept to the settings file, shown next to it in the administration.</summary>
internal enum FileOnlyReason
{
    /// <summary>The setting decides where data, keys, logs or backups live.</summary>
    DataLocation,

    /// <summary>The setting decides who reaches the server and what browsers are told about it.</summary>
    Access,

    /// <summary>The setting names a program the server runs, or the files handed to one.</summary>
    Programs,

    /// <summary>The setting decides where alerts and digests, with their contents, are sent.</summary>
    Destinations,

    /// <summary>The setting decides how values changed in the administration are used.</summary>
    SettingsScreen,
}
