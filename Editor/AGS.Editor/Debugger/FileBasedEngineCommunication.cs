using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Xml;

namespace AGS.Editor
{
    /// <summary>
    /// Exchanges messages with the engine using files; this works on any system.
    /// See FileBasedAGSDebugger in the engine for the other side of this.
    /// </summary>
    public class FileBasedEngineCommunication : IEngineCommunication
    {
        public event MessageReceivedHandler MessageReceived;

        // How long to wait for the engine to pick up a message
        private const int SEND_TIMEOUT_MS = 30000;

        private readonly string _instanceIdentifier;
        private readonly string _directory;
        private readonly string _sendFile;
        private readonly string _sendPartFile;
        private readonly string _receiveFile;
        private readonly BlockingCollection<string> _receivedMessages = new BlockingCollection<string>();
        private readonly ManualResetEventSlim _active = new ManualResetEventSlim(false);
        private volatile bool _shuttingDown = false;

        public FileBasedEngineCommunication()
        {
            _instanceIdentifier = Process.GetCurrentProcess().Id.ToString();
            _directory = Path.Combine(Path.GetTempPath(), "ags-editor-" + Path.GetRandomFileName());
            _sendFile = Path.Combine(_directory, "dbgsend_" + _instanceIdentifier + ".tmp");
            _sendPartFile = Path.Combine(_directory, "dbgsend_" + _instanceIdentifier + ".part");
            _receiveFile = Path.Combine(_directory, "dbgrecv_" + _instanceIdentifier + ".tmp");

            StartThread(ReceiverThread, "Engine message receiver thread");
            // We use a separate thread to handle the messages, because the engine waits
            // until each one is picked up, and handler may in turn wait for the engine
            StartThread(MessageHandlerThread, "Engine message handler thread");
        }

        private static void StartThread(ThreadStart start, string name)
        {
            Thread thread = new Thread(start);
            thread.Name = name;
            thread.IsBackground = true;
            thread.Start();
        }

        public string InstanceIdentifier
        {
            get { return _instanceIdentifier; }
        }

        public string EngineArgument
        {
            get { return "file=token:" + _instanceIdentifier + ",dir:" + _directory; }
        }

        public bool SupportedOnCurrentSystem
        {
            get { return true; }
        }

        public void ResetWithCurrentPath()
        {
        }

        private void ReceiverThread()
        {
            while (!_shuttingDown)
            {
                _active.Wait();
                string message = ReceiveMessage();
                if (message != null)
                {
                    _receivedMessages.Add(message);
                }
                else
                {
                    Thread.Sleep(1);
                }
            }
        }

        private string ReceiveMessage()
        {
            if (!File.Exists(_receiveFile))
            {
                return null;
            }

            try
            {
                string message = File.ReadAllText(_receiveFile, Encoding.UTF8);
                File.Delete(_receiveFile);
                return message;
            }
            catch (IOException)
            {
                return null; // try again later
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }

        private void MessageHandlerThread()
        {
            foreach (string message in _receivedMessages.GetConsumingEnumerable())
            {
                XmlDocument doc = new XmlDocument();
                try
                {
                    doc.LoadXml(message);
                }
                catch (XmlException)
                {
                    continue;
                }

                if (MessageReceived != null)
                {
                    MessageReceived(doc);
                }
            }
        }

        public void SendMessage(string data)
        {
            Stopwatch timer = Stopwatch.StartNew();
            while (File.Exists(_sendFile))
            {
                if (timer.ElapsedMilliseconds > SEND_TIMEOUT_MS)
                {
                    _active.Reset();
                }
                if (!_active.IsSet || _shuttingDown)
                {
                    return;
                }
                Thread.Sleep(1);
            }

            if (_active.IsSet)
            {
                // Write a temporary file and rename it, so the engine never reads a partial message
                File.WriteAllText(_sendPartFile, data, new UTF8Encoding(false));
                File.Move(_sendPartFile, _sendFile);
            }
        }

        public void ClientHasExited()
        {
            // Pick up the last message, if there's any
            string message = ReceiveMessage();
            if (message != null)
            {
                _receivedMessages.Add(message);
            }
            _active.Reset();
        }

        public void NewClient()
        {
            Directory.CreateDirectory(_directory);
            File.Delete(_sendFile);
            _active.Set();
        }

        public void Dispose()
        {
            _shuttingDown = true;
            _receivedMessages.CompleteAdding();
            _active.Set(); // let the thread exit
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, true);
            }
        }
    }
}
