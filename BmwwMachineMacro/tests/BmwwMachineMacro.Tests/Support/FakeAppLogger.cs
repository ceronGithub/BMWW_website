using System;
using System.Collections.Generic;
using BmwwMachineMacro.Core.Logging;

namespace BmwwMachineMacro.Tests.Support
{
    internal sealed class FakeAppLogger : IAppLogger
    {
        public List<string> Warnings { get; } = new List<string>();

        public void Info(string message)
        {
        }

        public void Warn(string message)
        {
            Warnings.Add(message);
        }

        public void Error(string message, Exception exception = null)
        {
        }
    }
}
