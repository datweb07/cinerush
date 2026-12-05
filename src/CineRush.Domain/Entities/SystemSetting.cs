using CineRush.Domain.Common;

namespace CineRush.Domain.Entities;

public class SystemSetting : BaseEntity
{
    public string Key { get; private set; } = string.Empty;
    public string Value { get; private set; } = string.Empty;
    public string Group { get; private set; } = "General";
    public string Description { get; private set; } = string.Empty;

    private SystemSetting() { }

    public SystemSetting(string key, string value, string group, string description)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new DomainException("SETTING_KEY_REQUIRED", "Setting key is required.");

        Key = key.Trim();
        Value = value?.Trim() ?? string.Empty;
        Group = string.IsNullOrWhiteSpace(group) ? "General" : group.Trim();
        Description = description?.Trim() ?? string.Empty;
    }

    public void UpdateValue(string value, DateTimeOffset utcNow)
    {
        Value = value?.Trim() ?? string.Empty;
        Touch(utcNow);
    }
}
