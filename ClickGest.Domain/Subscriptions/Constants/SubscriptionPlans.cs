using System;
using System.Collections.Generic;
using System.Text;

namespace ClickGest.Domain.Constants
{
    public static class SubscriptionPlans
    {
        public const string Trial = "trial";
        public const string Basic = "basic";
        public const string Premium = "premium";

        public static int GetMaxProducts(string planId) => planId switch
        {
            Trial => 20,
            Basic => 500,
            Premium => 0, // 0 = Ilimitado
            _ => 0
        };
    }
}
