using System;
using System.Collections.Generic;
using System.Text;

namespace ClickGest.Domain.Constants
{
    public static class SubscriptionStatuses
    {
        public const string Trialing = "trialing";
        public const string Active = "active";
        public const string PastDue = "past_due";
        public const string Unpaid = "unpaid";
        public const string Canceled = "canceled";

        public static bool CanAccessSystem(string statusId)
            => statusId is Active or Trialing or PastDue;
    }
}
