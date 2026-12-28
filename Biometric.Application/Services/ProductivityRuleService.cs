using BiometricSystem.Biometric.Application.Data;
using BiometricSystem.Biometric.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using static BiometricSystem.Biometric.Application.DTOs.MonitoringDto;

namespace BiometricSystem.Biometric.Application.Services;

public sealed class ProductivityRuleService
{
    private readonly AppDbContext _context;

    public ProductivityRuleService(AppDbContext context)
    {
        _context = context;
    }

    public async Task<List<ProductivityRuleDto>> GetProductivityRulesAsync()
    {
        return await _context.ProductivityRules
            .Where(r => r.IsActive)
            .OrderByDescending(r => r.Priority)
            .Select(r => new ProductivityRuleDto
            {
                Id = r.Id,
                RuleType = r.RuleType,
                MatchValue = r.MatchValue,
                Classification = r.Classification,
                Priority = r.Priority
            })
            .ToListAsync();
    }

    public async Task<ProductivityRuleDto> CreateProductivityRuleAsync(
ProductivityRuleDto request)
    {
        if (string.IsNullOrWhiteSpace(request.RuleType) ||
            string.IsNullOrWhiteSpace(request.MatchValue) ||
            string.IsNullOrWhiteSpace(request.Classification))
        {
            throw new ArgumentException(
                "Rule type, match value and classification are required.");
        }

        var ruleType = NormalizeRuleType(request.RuleType);
        var classification = NormalizeClassification(request.Classification);

        if (ruleType == null || classification == null)
            throw new ArgumentException("Invalid rule type or classification.");

        if (string.IsNullOrWhiteSpace(request.MatchValue) ||
            request.MatchValue.Trim().Length > 500)
        {
            throw new ArgumentException("Invalid match value.");
        }

        if (request.Priority < 1)
            throw new ArgumentException("Priority must be at least 1.");

        if (!new[] { "Application", "Website" }
            .Contains(ruleType, StringComparer.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "Rule type must be Application or Website.");
        }

        if (!new[] { "Productive", "Unproductive", "Neutral" }
            .Contains(classification, StringComparer.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "Invalid productivity classification.");
        }

        if (request.Priority < 1)
            throw new ArgumentException("Priority must be at least 1.");

        var duplicateExists = await _context.ProductivityRules
            .AnyAsync(x =>
               x.IsActive &&
               x.RuleType == ruleType &&
               x.MatchValue == request.MatchValue.Trim());

        if (duplicateExists)
            throw new ArgumentException("This productivity rule already exists.");

        var rule = new ProductivityRule
        {
            RuleType = ruleType,
            MatchValue = request.MatchValue.Trim(),
            Classification = classification,
            Priority = request.Priority,
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        };

        _context.ProductivityRules.Add(rule);

        await _context.SaveChangesAsync();

        return new ProductivityRuleDto
        {
            Id = rule.Id,
            RuleType = rule.RuleType,
            MatchValue = rule.MatchValue,
            Classification = rule.Classification,
            Priority = rule.Priority
        };
    }

    //delete productivity rule soft delete
    public async Task<bool> DeleteProductivityRuleAsync(int id)
    {
        var rule = await _context.ProductivityRules
            .FirstOrDefaultAsync(r => r.Id == id);

        if (rule == null)
            return false;

        _context.ProductivityRules.Remove(rule);

        await _context.SaveChangesAsync();

        return true;
    }
    // ------------------------------------------------
    // DEVICE AUTHENTICATION
    // ------------------------------------------------


    public async Task<ProductivityRuleDto?> UpdateProductivityRuleAsync(int id, ProductivityRuleDto request)
    {
        var rule = await _context.ProductivityRules
            .FirstOrDefaultAsync(r => r.Id == id && r.IsActive);

        if (rule == null)
            return null;

        if (string.IsNullOrWhiteSpace(request.RuleType) ||
            string.IsNullOrWhiteSpace(request.MatchValue) ||
            string.IsNullOrWhiteSpace(request.Classification))
        {
            throw new ArgumentException(
                "Rule type, match value and classification are required.");
        }

        var ruleType = NormalizeRuleType(request.RuleType);
        var classification = NormalizeClassification(request.Classification);

        if (ruleType == null || classification == null)
            throw new ArgumentException("Invalid rule type or classification.");

        if (string.IsNullOrWhiteSpace(request.MatchValue) ||
            request.MatchValue.Trim().Length > 500)
        {
            throw new ArgumentException("Invalid match value.");
        }

        if (request.Priority < 1)
            throw new ArgumentException("Priority must be at least 1.");

        if (!new[] { "Application", "Website" }
            .Contains(ruleType, StringComparer.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "Rule type must be Application or Website.");
        }

        if (!new[] { "Productive", "Unproductive", "Neutral" }
            .Contains(classification, StringComparer.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "Invalid productivity classification.");
        }

        if (request.Priority < 1)
            throw new ArgumentException("Priority must be at least 1.");

        rule.RuleType = ruleType;
        rule.MatchValue = request.MatchValue.Trim();
        rule.Classification = classification;
        rule.Priority = request.Priority;

        await _context.SaveChangesAsync();

        return new ProductivityRuleDto
        {
            Id = rule.Id,
            RuleType = rule.RuleType,
            MatchValue = rule.MatchValue,
            Classification = rule.Classification,
            Priority = rule.Priority
        };
    }


    private static string? NormalizeRuleType(string? value)
    {
        if (string.Equals(value?.Trim(), "Application",
            StringComparison.OrdinalIgnoreCase))
            return "Application";

        if (string.Equals(value?.Trim(), "Website",
            StringComparison.OrdinalIgnoreCase))
            return "Website";

        return null;
    }

    private static string? NormalizeClassification(string? value)
    {
        if (string.Equals(value?.Trim(), "Productive",
            StringComparison.OrdinalIgnoreCase))
            return "Productive";

        if (string.Equals(value?.Trim(), "Unproductive",
            StringComparison.OrdinalIgnoreCase))
            return "Unproductive";

        if (string.Equals(value?.Trim(), "Neutral",
            StringComparison.OrdinalIgnoreCase))
            return "Neutral";

        return null;
    }

    public async Task ClassifyActivitiesAsync(
    List<EmployeeActivityLog> activities)
    {
        if (activities.Count == 0)
            return;

        var rules = await _context.ProductivityRules
            .AsNoTracking()
            .Where(x => x.IsActive)
            .OrderByDescending(x => x.Priority)
            .ThenBy(x => x.Id)
            .ToListAsync();

        foreach (var activity in activities)
        {
            activity.ProductivityCategory =
                ClassifyActivity(activity, rules);
        }
    }
    private static string ClassifyActivity(EmployeeActivityLog activity, List<ProductivityRule> rules)
    {
        foreach (var rule in rules)
        {
            if (rule.RuleType.Equals(
                "Application",
                StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(activity.ApplicationName))
                    continue;

                var applicationName = Path.GetFileName(
                    activity.ApplicationName.Trim());

                var matchValue = Path.GetFileName(
                    rule.MatchValue.Trim());

                if (applicationName.Equals(
                    matchValue,
                    StringComparison.OrdinalIgnoreCase))
                {
                    return rule.Classification;
                }
            }

            else if (rule.RuleType.Equals(
                "Website",
                StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(activity.WebsiteUrl))
                    continue;

                if (WebsiteMatches(activity.WebsiteUrl, rule.MatchValue))
                {
                    return rule.Classification;
                }
            }
        }

        return "Unclassified";
    }



    private static bool WebsiteMatches(string websiteUrl, string ruleValue)
    {
        if (!Uri.TryCreate(
            websiteUrl,
            UriKind.Absolute,
            out var activityUri))
        {
            return false;
        }

        var normalizedRule = ruleValue.Trim()
            .TrimEnd('.')
            .ToLowerInvariant();

        string ruleHost;

        if (Uri.TryCreate(
            normalizedRule.Contains("://")
                ? normalizedRule
                : $"https://{normalizedRule}",
            UriKind.Absolute,
            out var ruleUri))
        {
            ruleHost = ruleUri.Host;
        }
        else
        {
            return false;
        }

        var activityHost = activityUri.Host
            .TrimEnd('.')
            .ToLowerInvariant();

        // Exact domain or a genuine subdomain.
        return activityHost == ruleHost ||
               activityHost.EndsWith("." + ruleHost,
                   StringComparison.OrdinalIgnoreCase);
    }

}