using System;
using System.Collections.Generic;
using System.Linq;
using Money.Management.Entities;

namespace Money.Management.DomainServices
{
    /// <summary>
    /// One part of a loan: the amount first lent, or one top-up, with what is still owed on it.
    /// </summary>
    public class CreditPortion
    {
        /// <summary>The loan's id for the original amount, otherwise the top-up's id.</summary>
        public Guid Id { get; init; }
        public bool IsOriginal { get; init; }
        public DateTime Date { get; init; }
        public decimal Amount { get; init; }
        public decimal InterestRate { get; init; }
        public decimal InterestAmount { get; init; }
        public string? Note { get; init; }

        /// <summary>Interest charged on this part's unpaid remainder after part payments.</summary>
        public decimal InterestOnRemaining { get; internal set; }
        public decimal Paid { get; internal set; }

        public decimal TotalDue => Amount + InterestAmount + InterestOnRemaining;
        public decimal Outstanding => Math.Max(0, TotalDue - Paid);

        // Applies up to `amount` to this part and returns what is left over.
        internal decimal Apply(decimal amount)
        {
            var applied = Math.Min(amount, Outstanding);
            Paid += applied;
            return amount - applied;
        }
    }

    /// <summary>
    /// Splits a loan's balance into its parts (the original amount and each top-up).
    /// The loan itself keeps only one balance, so this replays the top-ups and payments in the
    /// order they were recorded:
    /// <list type="bullet">
    /// <item>A payment for one part pays that part first; anything above its balance goes to the
    /// other parts, oldest first.</item>
    /// <item>A payment on the whole loan pays the oldest parts first.</item>
    /// <item>Money paid before a top-up existed and left over (an overpayment) counts towards it, as
    /// it does on the loan's own balance.</item>
    /// <item>Interest charged on the remainder goes to the part that was paid, or across the parts
    /// still owing in proportion to their balances for a payment on the whole loan.</item>
    /// </list>
    /// </summary>
    public static class CreditPortionCalculator
    {
        public static List<CreditPortion> Calculate(
            Credit credit,
            IEnumerable<CreditTopUp> topUps,
            IEnumerable<Payment> payments)
        {
            var topUpList = topUps
                .Where(t => t.CreditId == credit.Id)
                .OrderBy(t => t.CreationTime).ThenBy(t => t.TopUpDate)
                .ToList();
            var paymentList = payments
                .Where(p => p.CreditId == credit.Id)
                .OrderBy(p => p.CreationTime).ThenBy(p => p.PaymentDate)
                .ToList();

            // The loan's totals include every top-up and every interest charge; what is left is the original amount.
            var originalAmount = Math.Max(0, credit.PrincipalAmount - topUpList.Sum(t => t.Amount));
            var originalInterest = Math.Max(0,
                credit.InterestAmount - topUpList.Sum(t => t.InterestAmount) - paymentList.Sum(p => p.InterestAdded));

            var original = new CreditPortion
            {
                Id = credit.Id,
                IsOriginal = true,
                Date = credit.IssuedDate,
                Amount = originalAmount,
                InterestAmount = originalInterest,
                InterestRate = originalAmount > 0 ? Math.Round(originalInterest / originalAmount * 100, 2) : credit.InterestRate,
            };

            var portions = new List<CreditPortion> { original };
            var active = new List<CreditPortion> { original };
            var unapplied = 0m; // paid above every balance at the time

            // Top-ups and payments in the order they were recorded.
            var events = topUpList.Select(t => (Time: t.CreationTime, TopUp: t, Payment: (Payment?)null))
                .Concat(paymentList.Select(p => (Time: p.CreationTime, TopUp: (CreditTopUp?)null, Payment: (Payment?)p)))
                .OrderBy(e => e.Time)
                .ThenBy(e => e.TopUp == null ? 1 : 0)
                .ToList();

            foreach (var e in events)
            {
                if (e.TopUp != null)
                {
                    var portion = new CreditPortion
                    {
                        Id = e.TopUp.Id,
                        Date = e.TopUp.TopUpDate,
                        Amount = e.TopUp.Amount,
                        InterestRate = e.TopUp.InterestRate,
                        InterestAmount = e.TopUp.InterestAmount,
                        Note = e.TopUp.Note,
                    };
                    portions.Add(portion);
                    active.Add(portion);
                    unapplied = portion.Apply(unapplied);
                    continue;
                }

                var payment = e.Payment!;
                var target = payment.PortionId == null ? null : active.FirstOrDefault(p => p.Id == payment.PortionId);
                var left = payment.Amount;
                if (target != null)
                {
                    left = target.Apply(left);
                }
                foreach (var portion in active)
                {
                    if (left <= 0) break;
                    left = portion.Apply(left);
                }
                unapplied += left;

                if (payment.InterestAdded > 0)
                {
                    ChargeInterest(target, active, payment.InterestAdded);
                }
            }

            return portions;
        }

        private static void ChargeInterest(CreditPortion? target, List<CreditPortion> active, decimal interest)
        {
            if (target != null && target.Outstanding > 0)
            {
                target.InterestOnRemaining += interest;
                return;
            }

            var owing = active.Where(p => p.Outstanding > 0).ToList();
            if (owing.Count == 0)
            {
                (target ?? active[0]).InterestOnRemaining += interest;
                return;
            }

            // In proportion to each part's balance; the last part takes the rounding difference.
            var totalOwing = owing.Sum(p => p.Outstanding);
            var shares = owing.Select(p => Math.Round(interest * p.Outstanding / totalOwing, 2)).ToList();
            shares[^1] = interest - shares.Take(shares.Count - 1).Sum();
            for (var i = 0; i < owing.Count; i++)
            {
                owing[i].InterestOnRemaining += shares[i];
            }
        }
    }
}
