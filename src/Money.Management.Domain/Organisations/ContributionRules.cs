using System.Text.RegularExpressions;
using Volo.Abp;

namespace Money.Management.Organisations
{
    /// <summary>Shared money and text rules for the Organisations/Contributions module.</summary>
    public static class ContributionRules
    {
        private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);

        /// <summary>Amount must be greater than 0, have at most 2 decimal places and fit decimal(18,2).</summary>
        public static decimal EnsureValidAmount(decimal amount, string fieldName)
        {
            if (amount <= 0 || decimal.Round(amount, 2) != amount || amount > (decimal)OrganisationConsts.MaxAmount)
            {
                throw new BusinessException(
                        MoneyManagementDomainErrorCodes.InvalidContributionAmount,
                        $"{fieldName} must be greater than zero and have at most two decimal places.")
                    .WithData("Field", fieldName)
                    .WithData("Amount", amount);
            }

            return amount;
        }

        /// <summary>Optional amount: null is allowed, otherwise the same rules as <see cref="EnsureValidAmount"/>.</summary>
        public static decimal? EnsureValidOptionalAmount(decimal? amount, string fieldName) =>
            amount.HasValue ? EnsureValidAmount(amount.Value, fieldName) : null;

        /// <summary>Trims, collapses inner whitespace and enforces required/max length.</summary>
        public static string CleanRequired(string? value, string fieldName, int maxLength)
        {
            var cleaned = CollapseWhitespace(value);
            Check.NotNullOrWhiteSpace(cleaned, fieldName);
            Check.Length(cleaned, fieldName, maxLength);
            return cleaned!;
        }

        /// <summary>Optional single-line text: trimmed, inner whitespace collapsed, empty becomes null.</summary>
        public static string? CleanOptional(string? value, string fieldName, int maxLength)
        {
            var cleaned = CollapseWhitespace(value);
            if (string.IsNullOrEmpty(cleaned)) return null;
            Check.Length(cleaned, fieldName, maxLength);
            return cleaned;
        }

        /// <summary>Optional multi-line text (notes, descriptions): trimmed, inner whitespace kept.</summary>
        public static string? CleanOptionalText(string? value, string fieldName, int maxLength)
        {
            var cleaned = value?.Trim();
            if (string.IsNullOrEmpty(cleaned)) return null;
            Check.Length(cleaned, fieldName, maxLength);
            return cleaned;
        }

        private static string? CollapseWhitespace(string? value) =>
            value == null ? null : Whitespace.Replace(value, " ").Trim();

        /// <summary>
        /// Grouping key for a contributor's name: case and spacing are ignored ("john  SMITH" = "John Smith"),
        /// spelling is not ("Jon" is not "John"). Spelling differences are fixed by renaming, never guessed.
        /// </summary>
        public static string NormalizeContributorName(string? name)
        {
            var cleaned = CollapseWhitespace(name);
            if (string.IsNullOrEmpty(cleaned))
            {
                throw new BusinessException(MoneyManagementDomainErrorCodes.ContributorNameRequired, "Contributor name is required.");
            }

            return cleaned.ToUpperInvariant();
        }

        public static string EnsureReason(string? reason)
        {
            var cleaned = reason?.Trim();
            if (string.IsNullOrEmpty(cleaned))
            {
                throw new BusinessException(MoneyManagementDomainErrorCodes.ReversalReasonRequired, "A reason is required.");
            }

            Check.Length(cleaned, nameof(reason), OrganisationConsts.MaxReasonLength);
            return cleaned;
        }
    }
}
