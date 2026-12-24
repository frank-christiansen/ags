using AGS.Types;
using System;
using System.IO;
using System.Runtime.InteropServices;

namespace AGS.Editor
{
    /// <summary>
    /// Plays audio clips of all types using the same libraries as the engine does.
    /// </summary>
    public class SDLPlayer : IAudioPreviewer
    {
        public event PlayFinishedHandler PlayFinished;

        private const string NATIVE_LIBRARY = "agsnative";

        [DllImport(NATIVE_LIBRARY)]
        private static extern IntPtr AgsAudio_Open(string fileName);
        [DllImport(NATIVE_LIBRARY)]
        private static extern IntPtr AgsAudio_GetError();
        [DllImport(NATIVE_LIBRARY)]
        private static extern void AgsAudio_Close(IntPtr player);
        [DllImport(NATIVE_LIBRARY)]
        private static extern void AgsAudio_Play(IntPtr player);
        [DllImport(NATIVE_LIBRARY)]
        private static extern void AgsAudio_Stop(IntPtr player);
        [DllImport(NATIVE_LIBRARY)]
        private static extern void AgsAudio_SetPaused(IntPtr player, [MarshalAs(UnmanagedType.I1)] bool paused);
        [DllImport(NATIVE_LIBRARY)]
        [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool AgsAudio_IsPlaying(IntPtr player);
        [DllImport(NATIVE_LIBRARY)]
        private static extern int AgsAudio_GetPosition(IntPtr player);
        [DllImport(NATIVE_LIBRARY)]
        private static extern int AgsAudio_GetLength(IntPtr player);
        [DllImport(NATIVE_LIBRARY)]
        private static extern int AgsAudio_GetFrequency(IntPtr player);
        [DllImport(NATIVE_LIBRARY)]
        private static extern int AgsAudio_GetChannels(IntPtr player);

        private AudioClip _audioClip;
        private IntPtr _player;
        private bool _started;

        public SDLPlayer(AudioClip clip)
        {
            if (!File.Exists(clip.CacheFileName))
            {
                throw new AGSEditorException("AudioClip file is missing from the audio cache");
            }

            _audioClip = clip;
            _player = AgsAudio_Open(clip.CacheFileName);
            if (_player == IntPtr.Zero)
            {
                throw new AGSEditorException("Unable to play the audio file: " + Marshal.PtrToStringAnsi(AgsAudio_GetError()));
            }
        }

        public AudioClip Clip
        {
            get { return _audioClip; }
        }

        public void Play()
        {
            AgsAudio_Play(_player);
            _started = true;
        }

        public bool IsPlaying()
        {
            return _started && AgsAudio_IsPlaying(_player);
        }

        public void Poll()
        {
            if (_started && !AgsAudio_IsPlaying(_player))
            {
                Stop();
            }
        }

        public int GetPositionMs()
        {
            return AgsAudio_GetPosition(_player);
        }

        public int GetLengthMs()
        {
            return AgsAudio_GetLength(_player);
        }

        public MediaInfo GetMediaInfo()
        {
            if (_audioClip.FileType == AudioClipFileType.MIDI)
            {
                // MediaInfo is not applicable to MIDI
                return new MediaInfo(0, 0, 0);
            }
            return new MediaInfo(AgsAudio_GetFrequency(_player), AgsAudio_GetChannels(_player), 0);
        }

        public void Pause()
        {
            AgsAudio_SetPaused(_player, true);
        }

        public void Resume()
        {
            AgsAudio_SetPaused(_player, false);
        }

        public void Stop()
        {
            if (_started)
            {
                _started = false;
                AgsAudio_Stop(_player);
                PlayFinished?.Invoke(this);
            }
        }

        public void Dispose()
        {
            if (_player != IntPtr.Zero)
            {
                AgsAudio_Close(_player);
                _player = IntPtr.Zero;
            }
        }
    }
}
