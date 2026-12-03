using System.Text.RegularExpressions;
using ClaimsDesk.Claims.Api.Domain;
using FluentValidation;

namespace ClaimsDesk.Claims.Api.Contracts;

public sealed record ClaimLineInput(string CptCode, string[] IcdCodes, int Units, decimal ChargeAmount);
public sealed record CreateClaimRequest(int PatientId, DateOnly DateOfService, List<ClaimLineInput> Lines);
public sealed record ChangeStatusRequest(ClaimStatus Status, decimal? AllowedAmount, decimal? PaidAmount,
    string? DenialReason, string? Note);
public sealed record ImportClaimRequest(Guid SourceDocumentId, string MemberId, string? PayerName, DateOnly DateOfService,
    ClaimStatus Status, List<ClaimLineInput> Lines, decimal? AllowedAmount, decimal? PaidAmount, string? DenialReason);

public sealed class ClaimLineValidator : AbstractValidator<ClaimLineInput>
{
    public ClaimLineValidator()
    {
        RuleFor(l => l.CptCode).NotEmpty().Matches(ClaimRules.CptPattern, RegexOptions.IgnoreCase)
            .WithMessage("CPT code must be 5 characters, for example 99213.");
        RuleFor(l => l.IcdCodes).NotEmpty().Must(c => c is null || c.Length <= 4)
            .WithMessage("Each line needs 1 to 4 ICD-10 codes.");
        RuleForEach(l => l.IcdCodes).Matches(ClaimRules.IcdPattern, RegexOptions.IgnoreCase)
            .WithMessage("'{PropertyValue}' isn't a valid ICD-10-CM code, for example E11.9.");
        RuleFor(l => l.Units).InclusiveBetween(1, 999);
        RuleFor(l => l.ChargeAmount).GreaterThan(0).LessThanOrEqualTo(100_000).PrecisionScale(12, 2, true);
    }
}

public sealed class CreateClaimValidator : AbstractValidator<CreateClaimRequest>
{
    public CreateClaimValidator(TimeProvider clock)
    {
        RuleFor(x => x.PatientId).GreaterThan(0);
        RuleFor(x => x.DateOfService)
            .GreaterThan(new DateOnly(2000, 1, 1))
            .Must(d => d <= Today(clock))
            .WithMessage("Date of service can't be in the future.");
        RuleFor(x => x.Lines).NotEmpty().Must(l => l is null || l.Count <= 50).WithMessage("A claim needs 1 to 50 lines.");
        RuleForEach(x => x.Lines).SetValidator(new ClaimLineValidator());
    }

    internal static DateOnly Today(TimeProvider clock) => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
}

public sealed class ChangeStatusValidator : AbstractValidator<ChangeStatusRequest>
{
    public ChangeStatusValidator()
    {
        RuleFor(x => x.Status).IsInEnum();
        When(x => x.Status is ClaimStatus.Paid or ClaimStatus.PartiallyPaid, () =>
        {
            RuleFor(x => x.AllowedAmount).NotNull().GreaterThanOrEqualTo(0);
            RuleFor(x => x.PaidAmount).NotNull().GreaterThanOrEqualTo(0)
                .LessThanOrEqualTo(x => x.AllowedAmount).WithMessage("Paid can't be more than allowed.");
        });
        When(x => x.Status == ClaimStatus.Denied, () => RuleFor(x => x.DenialReason).NotEmpty().MaximumLength(200));
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

public sealed class ImportClaimValidator : AbstractValidator<ImportClaimRequest>
{
    public ImportClaimValidator(TimeProvider clock)
    {
        RuleFor(x => x.SourceDocumentId).NotEmpty();
        RuleFor(x => x.MemberId).NotEmpty().MaximumLength(40);
        RuleFor(x => x.DateOfService)
            .GreaterThan(new DateOnly(2000, 1, 1))
            .Must(d => d <= CreateClaimValidator.Today(clock))
            .WithMessage("Date of service can't be in the future.");
        RuleFor(x => x.Status).Must(s => s is ClaimStatus.Paid or ClaimStatus.PartiallyPaid or ClaimStatus.Denied)
            .WithMessage("An imported claim must be Paid, PartiallyPaid or Denied.");
        RuleFor(x => x.Lines).NotEmpty().Must(l => l is null || l.Count <= 50).WithMessage("A claim needs 1 to 50 lines.");
        RuleForEach(x => x.Lines).SetValidator(new ClaimLineValidator());
        When(x => x.Status is ClaimStatus.Paid or ClaimStatus.PartiallyPaid, () =>
        {
            RuleFor(x => x.AllowedAmount).NotNull().GreaterThanOrEqualTo(0);
            RuleFor(x => x.PaidAmount).NotNull().GreaterThanOrEqualTo(0)
                .LessThanOrEqualTo(x => x.AllowedAmount).WithMessage("Paid can't be more than allowed.");
        });
        When(x => x.Status == ClaimStatus.Denied, () => RuleFor(x => x.DenialReason).NotEmpty().MaximumLength(200));
    }
}