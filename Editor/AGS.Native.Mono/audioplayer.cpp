//=============================================================================
//
// Adventure Game Studio (AGS)
//
// Copyright (C) 1999-2011 Chris Jones and 2011-2026 various contributors
// The full list of copyright holders can be found in the Copyright.txt
// file, which is part of this source code distribution.
//
// The AGS source code is provided under the Artistic License 2.0.
// A copy of this license can be found in the file License.txt and at
// https://opensource.org/license/artistic-2-0/
//
//=============================================================================
//
// Simple audio clip player for the Editor's audio preview,
// uses same libraries as the engine does.
//
//=============================================================================
#include <algorithm>
#include <atomic>
#include <memory>
#include <string.h>
#include <SDL.h>
#include <SDL_sound.h>

#define AGSAPI extern "C" __attribute__((visibility("default")))

namespace
{

class AudioPlayer
{
public:
    ~AudioPlayer()
    {
        if (_device)
            SDL_CloseAudioDevice(_device);
        if (_sample)
            Sound_FreeSample(_sample);
    }

    bool Open(const char *filename)
    {
        _sample = Sound_NewSampleFromFile(filename, nullptr, BufferSize);
        if (!_sample)
        {
            SDL_SetError("%s", Sound_GetError());
            return false;
        }

        SDL_AudioSpec want = {}, have;
        want.freq = _sample->actual.rate;
        want.format = _sample->actual.format;
        want.channels = _sample->actual.channels;
        want.samples = 2048;
        want.callback = &AudioPlayer::Callback;
        want.userdata = this;
        _bytesPerSec = want.freq * want.channels * (SDL_AUDIO_BITSIZE(want.format) / 8);
        _silence = (want.format == AUDIO_U8) ? 0x80 : 0;
        _device = SDL_OpenAudioDevice(nullptr, 0, &want, &have, 0);
        return _device != 0;
    }

    void Play()
    {
        SDL_LockAudioDevice(_device);
        if (_decoded > 0 || _atEnd)
            Sound_Rewind(_sample);
        _decoded = _bufAt = 0;
        _played = 0;
        _atEnd = false;
        _playing = true;
        SDL_UnlockAudioDevice(_device);
        SDL_PauseAudioDevice(_device, 0);
    }

    void Stop()
    {
        SDL_PauseAudioDevice(_device, 1);
        _playing = false;
    }

    void SetPaused(bool paused) { SDL_PauseAudioDevice(_device, paused ? 1 : 0); }
    bool IsPlaying() const { return _playing; }
    int GetPositionMs() const { return static_cast<int>(_played * 1000 / _bytesPerSec); }
    int GetLengthMs() const { return std::max(0, Sound_GetDuration(_sample)); }
    int GetFrequency() const { return _sample->actual.rate; }
    int GetChannels() const { return _sample->actual.channels; }

private:
    static const int BufferSize = 16 * 1024;

    static void SDLCALL Callback(void *userdata, Uint8 *stream, int len)
    {
        static_cast<AudioPlayer*>(userdata)->Fill(stream, len);
    }

    void Fill(Uint8 *stream, int len)
    {
        while (len > 0 && _playing)
        {
            if (_bufAt >= _decoded)
            {
                _bufAt = 0;
                _decoded = _atEnd ? 0 : Sound_Decode(_sample);
                _atEnd = (_sample->flags & (SOUND_SAMPLEFLAG_EOF | SOUND_SAMPLEFLAG_ERROR)) != 0;
                if (_decoded == 0)
                {
                    if (_atEnd)
                        _playing = false;
                    break;
                }
            }
            const int count = std::min<int>(len, _decoded - _bufAt);
            memcpy(stream, static_cast<const Uint8*>(_sample->buffer) + _bufAt, count);
            _bufAt += count;
            _played += count;
            stream += count;
            len -= count;
        }
        memset(stream, _silence, len);
    }

    Sound_Sample *_sample = nullptr;
    SDL_AudioDeviceID _device = 0;
    int64_t _bytesPerSec = 1;
    Uint8 _silence = 0;
    Uint32 _decoded = 0;
    Uint32 _bufAt = 0;
    bool _atEnd = false;
    std::atomic<int64_t> _played{0};
    std::atomic<bool> _playing{false};
};

} // namespace

// Opens the audio file; returns null on error, its text is retrieved by AgsAudio_GetError()
AGSAPI AudioPlayer *AgsAudio_Open(const char *filename)
{
    static bool initialized = false;
    if (!initialized)
    {
        if (SDL_InitSubSystem(SDL_INIT_AUDIO) != 0)
            return nullptr;
        if (!Sound_Init())
        {
            SDL_SetError("%s", Sound_GetError());
            return nullptr;
        }
        initialized = true;
    }

    std::unique_ptr<AudioPlayer> player(new AudioPlayer());
    return player->Open(filename) ? player.release() : nullptr;
}

AGSAPI const char *AgsAudio_GetError() { return SDL_GetError(); }
AGSAPI void AgsAudio_Close(AudioPlayer *player) { delete player; }
AGSAPI void AgsAudio_Play(AudioPlayer *player) { player->Play(); }
AGSAPI void AgsAudio_Stop(AudioPlayer *player) { player->Stop(); }
AGSAPI void AgsAudio_SetPaused(AudioPlayer *player, bool paused) { player->SetPaused(paused); }
AGSAPI bool AgsAudio_IsPlaying(AudioPlayer *player) { return player->IsPlaying(); }
AGSAPI int AgsAudio_GetPosition(AudioPlayer *player) { return player->GetPositionMs(); }
AGSAPI int AgsAudio_GetLength(AudioPlayer *player) { return player->GetLengthMs(); }
AGSAPI int AgsAudio_GetFrequency(AudioPlayer *player) { return player->GetFrequency(); }
AGSAPI int AgsAudio_GetChannels(AudioPlayer *player) { return player->GetChannels(); }
