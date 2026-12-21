using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace RecordSift.Benchmarks
{
    internal sealed class CancellationProbe : IDisposable
    {
        private readonly CancellationTokenSource _source = new CancellationTokenSource();

        internal long Timestamp { get; private set; }
        internal CancellationToken Token => _source.Token;

        internal void Signal()
        {
            if (Timestamp != 0) return;
            Timestamp = Stopwatch.GetTimestamp();
            _source.Cancel();
        }

        public void Dispose()
        {
            _source.Dispose();
        }
    }

    internal sealed class CancelingTextReader : TextReader
    {
        private readonly StringReader _reader;
        private readonly CancellationProbe _probe;

        internal CancelingTextReader(string text, CancellationProbe probe)
        {
            _reader = new StringReader(text);
            _probe = probe;
        }

        public override int Read(char[] buffer, int index, int count)
        {
            _probe.Signal();
            return _reader.Read(buffer, index, count);
        }

        public override int Read()
        {
            _probe.Signal();
            return _reader.Read();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _reader.Dispose();
            base.Dispose(disposing);
        }
    }

    internal sealed class CancelingStream : MemoryStream
    {
        private readonly CancellationProbe _probe;

        internal CancelingStream(byte[] bytes, CancellationProbe probe) : base(bytes, false)
        {
            _probe = probe;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            _probe.Signal();
            return base.Read(buffer, offset, count);
        }
    }
}
