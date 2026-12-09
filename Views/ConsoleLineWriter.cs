using System;
using System.IO;
using System.Text;
using System.Threading;

namespace BF6_Voice_Switcher
{
    /// <summary>把 Console 输出按行转发给界面的 TextWriter（线程安全）。</summary>
    internal sealed class ConsoleLineWriter : TextWriter
    {
        private readonly Action<string> _onLine;
        private readonly StringBuilder _buffer = new();
        private readonly object _gate = new();

        public ConsoleLineWriter(Action<string> onLine) => _onLine = onLine;

        public override Encoding Encoding => Encoding.UTF8;

        public override void Write(char value)
        {
            lock (_gate)
            {
                AppendChar(value);
            }
        }

        public override void Write(string? value)
        {
            if (value == null)
            {
                return;
            }

            lock (_gate)
            {
                foreach (var ch in value)
                {
                    AppendChar(ch);
                }
            }
        }

        public override void Write(char[] buffer, int index, int count)
        {
            lock (_gate)
            {
                for (var i = index; i < index + count; i++)
                {
                    AppendChar(buffer[i]);
                }
            }
        }

        private void AppendChar(char value)
        {
            if (value == '\n')
            {
                var line = _buffer.ToString();
                _buffer.Clear();
                _onLine(line.TrimEnd('\r'));
            }
            else if (value != '\r')
            {
                _buffer.Append(value);
            }
        }
    }
}
