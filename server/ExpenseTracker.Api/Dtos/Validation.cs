using System.ComponentModel.DataAnnotations;

namespace ExpenseTracker.Api.Dtos;

/// <summary>
/// Keeps dates between 1900 and 2200. Anything outside is a typo or a crafted request, and dates near
/// the edge of the calendar would break the "next month / next year" arithmetic.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class ReasonableDateAttribute() : ValidationAttribute("{0} must be between 1900 and 2200.")
{
    public override bool IsValid(object? value) =>
        value is not DateOnly d || d.Year is >= 1900 and <= 2200;
}
