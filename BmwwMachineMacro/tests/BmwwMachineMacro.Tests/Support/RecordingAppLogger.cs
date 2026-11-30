using System;
using System.Collections.Generic;
using BmwwMachineMacro.Core.Logging;

namespace BmwwMachineMacro.Tests.Support
{
    internal sealed class RecordingAppLogger : IAppLogger
    {
        private readonly object _sync = new object();
        private readonly List<string> _messages = new List<string>();

        public string[] Messages
        {
            get
            {
                lock (_sync)
                {
                    return _messages.ToArray();
                }
            }
        }

        public void Info(string message)
        {
            Add("INFO " + message);
        }

        public void Warn(string message)
        {
            Add("WARN " + message);
        }

        public void Error(string message, Exception exception = null)
        {
            Add("ERROR " + message);
        }

        private void Add(string message)
        {
            lock (_sync)
            {
                _messages.Add(message);
            }
        }
    }
}
