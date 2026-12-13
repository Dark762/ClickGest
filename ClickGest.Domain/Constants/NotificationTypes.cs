using System;
using System.Collections.Generic;
using System.Text;

namespace ClickGest.Domain.Constants
{
    public static class NotificationTypes
    {
        public const string TrialExpiring7D = "TRIAL_EXPIRING_7D";
        public const string TrialExpiring1D = "TRIAL_EXPIRING_1D";
        public const string SubExpired = "SUB_EXPIRED";
        public const string PaymentSuccess = "PAYMENT_SUCCESS";
    }
}
