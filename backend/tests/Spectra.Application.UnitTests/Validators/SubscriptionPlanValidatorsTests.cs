using FluentAssertions;
using Spectra.Application.DTOs.SubscriptionPlans;
using Spectra.Application.Validators.SubscriptionPlans;

namespace Spectra.Application.UnitTests.Validators;

public class SubscriptionPlanValidatorsTests
{
    private readonly CreateSubscriptionPlanRequestValidator _createValidator = new();
    private readonly UpdateSubscriptionPlanRequestValidator _updateValidator = new();

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(30)]
    public void CreateValidator_ShouldAcceptValidAnalyticsRetentionDays(int retentionDays)
    {
        var request = new CreateSubscriptionPlanRequest
        {
            Name = "Pro",
            Description = "Pro plan",
            IsDefault = true,
            HasAccessToGeneralAnalytics = true,
            HasAccessToUrlAnalytics = true,
            MaxUrlsLimit = 100,
            AnalyticsRetentionDays = retentionDays
        };

        var result = _createValidator.Validate(request);

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void CreateValidator_ShouldRejectAnalyticsRetentionDaysLessThanMinusOne()
    {
        var request = new CreateSubscriptionPlanRequest
        {
            Name = "Pro",
            Description = "Pro plan",
            IsDefault = true,
            HasAccessToGeneralAnalytics = true,
            HasAccessToUrlAnalytics = true,
            MaxUrlsLimit = 100,
            AnalyticsRetentionDays = -2
        };

        var result = _createValidator.Validate(request);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().ContainSingle(e =>
            e.PropertyName == nameof(CreateSubscriptionPlanRequest.AnalyticsRetentionDays) &&
            e.ErrorMessage == "AnalyticsRetentionDays must be greater than or equal to -1.");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(30)]
    public void UpdateValidator_ShouldAcceptValidAnalyticsRetentionDays(int retentionDays)
    {
        var request = new UpdateSubscriptionPlanRequest
        {
            Name = "Pro",
            Description = "Pro plan",
            IsActive = true,
            HasAccessToGeneralAnalytics = true,
            HasAccessToUrlAnalytics = true,
            MaxUrlsLimit = 100,
            AnalyticsRetentionDays = retentionDays
        };

        var result = _updateValidator.Validate(request);

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void UpdateValidator_ShouldRejectAnalyticsRetentionDaysLessThanMinusOne()
    {
        var request = new UpdateSubscriptionPlanRequest
        {
            Name = "Pro",
            Description = "Pro plan",
            IsActive = true,
            HasAccessToGeneralAnalytics = true,
            HasAccessToUrlAnalytics = true,
            MaxUrlsLimit = 100,
            AnalyticsRetentionDays = -2
        };

        var result = _updateValidator.Validate(request);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().ContainSingle(e =>
            e.PropertyName == nameof(UpdateSubscriptionPlanRequest.AnalyticsRetentionDays) &&
            e.ErrorMessage == "AnalyticsRetentionDays must be greater than or equal to -1.");
    }
}
