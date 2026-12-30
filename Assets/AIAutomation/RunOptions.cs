#if UNITY_EDITOR
using System;
using System.Collections.Generic;

namespace Gamekit2D
{
    // Route assistance is explicit and restricted to the main scenario.
    public sealed class RunOptions
    {
        public readonly bool Assisted, ShotAssist, StochasticRecovery, RepeatActions, FixedTime;
        public readonly bool FirstKey, RouteAssist;

        public RunOptions(string[] args)
        {
            var flags = new HashSet<string>(args, StringComparer.OrdinalIgnoreCase);
            Assisted = flags.Contains("-ellenAssisted");
            ShotAssist = flags.Contains("-ellenShotAssist");
            StochasticRecovery = flags.Contains("-ellenStochasticRecovery");
            RepeatActions = flags.Contains("-ellenRepeatActions");
            FixedTime = flags.Contains("-ellenFixedTime");
            FirstKey = flags.Contains("-ellenFirstKey");
            RouteAssist = flags.Contains("-ellenRouteAssist");
            if (RouteAssist && (!Assisted || !RepeatActions))
                throw new ArgumentException("RouteAssist requires Assisted and RepeatActions");
            if (Assisted != (ShotAssist || StochasticRecovery || RepeatActions))
                throw new ArgumentException("Select Assisted and at least one explicit assist together.");
        }

        public override string ToString() =>
            $"profile={(Assisted ? "Assisted" : "Baseline")} shot={ShotAssist} stochastic={StochasticRecovery} repeat={RepeatActions} fixedTime={FixedTime} routeAssist={RouteAssist}";
    }
}
#endif
