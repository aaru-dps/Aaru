// /***************************************************************************
// Aaru Data Preservation Suite
// ----------------------------------------------------------------------------
//
// Filename       : Sound.cs
// Author(s)      : Natalia Portillo <claunia@claunia.com>
//
// Component      : Core algorithms.
//
// --[ Description ] ----------------------------------------------------------
//
//     Plays a short sound to tell the user a long task has finished.
//
// --[ License ] --------------------------------------------------------------
//
//     This library is free software; you can redistribute it and/or modify
//     it under the terms of the GNU Lesser General Public License as
//     published by the Free Software Foundation; either version 2.1 of the
//     License, or (at your option) any later version.
//
//     This library is distributed in the hope that it will be useful, but
//     WITHOUT ANY WARRANTY; without even the implied warranty of
//     MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the GNU
//     Lesser General Public License for more details.
//
//     You should have received a copy of the GNU Lesser General Public
//     License along with this library; if not, see <http://www.gnu.org/licenses/>.
//
// ----------------------------------------------------------------------------
// Copyright © 2011-2026 Natalia Portillo
// ****************************************************************************/

using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Aaru.Logging;

namespace Aaru.Core;

/// <summary>Plays a short "ta-da" to tell the user a long task, like a dump, has finished</summary>
public static partial class Sound
{
    const string MODULE_NAME = "Sound";
    const int    SAMPLE_RATE = 44100;
    /// <summary>Maximum time to wait for an external player, in milliseconds</summary>
    const int PLAYER_TIMEOUT = 5000;

    const uint SND_SYNC      = 0x0000;
    const uint SND_MEMORY    = 0x0004;
    const uint SND_NODEFAULT = 0x0002;

    /// <summary>External players tried in order on Unix systems other than macOS, with their arguments</summary>
    static readonly (string Player, string Arguments)[] _unixPlayers =
    [
        ("pw-play", ""), ("paplay", ""), ("aplay", "-q "), ("play", "-q ")
    ];

    /// <summary>
    ///     Plays the "ta-da", waiting for it to finish. It never throws: when no way to play sound is found, it
    ///     rings the terminal bell instead.
    /// </summary>
    public static void PlayTaDa()
    {
        try
        {
            byte[] wave = CreateTaDa();

            if(OperatingSystem.IsWindows())
            {
                if(PlaySound(wave, IntPtr.Zero, SND_MEMORY | SND_SYNC | SND_NODEFAULT)) return;
            }
            else if(PlayWithExternalPlayer(wave)) return;
        }
        catch(Exception ex)
        {
            AaruLogging.Debug(MODULE_NAME, "Could not play sound: {0}", ex.Message);
        }

        // Ring the terminal bell
        Console.Write('\a');
    }

    /// <summary>Writes the sound to a temporary file and plays it with the system's command line player</summary>
    /// <param name="wave">RIFF WAVE file</param>
    /// <returns><c>true</c> if a player played it</returns>
    static bool PlayWithExternalPlayer(byte[] wave)
    {
        string path = Path.Combine(Path.GetTempPath(), $"aaru-tada-{Environment.ProcessId}.wav");

        try
        {
            File.WriteAllBytes(path, wave);

            (string Player, string Arguments)[] players =
                OperatingSystem.IsMacOS() ? [("afplay", "")] : _unixPlayers;

            foreach((string player, string arguments) in players)
            {
                try
                {
                    using var process = new Process();

                    process.StartInfo = new ProcessStartInfo
                    {
                        FileName               = player,
                        Arguments              = $"{arguments}\"{path}\"",
                        UseShellExecute        = false,
                        CreateNoWindow         = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError  = true
                    };

                    process.Start();

                    // Discard whatever the player prints, so it does not mess the console
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();

                    if(!process.WaitForExit(PLAYER_TIMEOUT))
                    {
                        process.Kill();

                        continue;
                    }

                    if(process.ExitCode == 0) return true;

                    AaruLogging.Debug(MODULE_NAME, "{0} exited with code {1}", player, process.ExitCode);
                }
                catch(Exception ex)
                {
                    // Player not installed
                    AaruLogging.Debug(MODULE_NAME, "Could not run {0}: {1}", player, ex.Message);
                }
            }

            return false;
        }
        finally
        {
            try
            {
                File.Delete(path);
            }
            catch(Exception ex)
            {
                AaruLogging.Debug(MODULE_NAME, "Could not remove {0}: {1}", path, ex.Message);
            }
        }
    }

    /// <summary>Synthesizes the "ta-da": a short major chord followed by a longer, higher one</summary>
    /// <returns>RIFF WAVE file, 16-bit mono PCM</returns>
    internal static byte[] CreateTaDa()
    {
        // C major chord, then the same an octave up with the fifth below on top
        double[] ta = [523.25, 659.25, 783.99];
        double[] da = [523.25, 659.25, 783.99, 1046.50];

        const int taSamples  = SAMPLE_RATE * 12 / 100;
        const int gapSamples = SAMPLE_RATE * 4  / 100;
        const int daSamples  = SAMPLE_RATE * 90 / 100;
        const int samples    = taSamples + gapSamples + daSamples;

        var pcm = new short[samples];

        AddChord(pcm, 0,                     taSamples, ta, 0.08);
        AddChord(pcm, taSamples + gapSamples, daSamples, da, 0.35);

        const int dataLength = samples * 2;
        var       wave       = new byte[44 + dataLength];

        WriteAscii(wave, 0, "RIFF");
        BitConverter.TryWriteBytes(wave.AsSpan(4), 36 + dataLength);
        WriteAscii(wave, 8,  "WAVE");
        WriteAscii(wave, 12, "fmt ");
        BitConverter.TryWriteBytes(wave.AsSpan(16), 16);              // Format chunk length
        BitConverter.TryWriteBytes(wave.AsSpan(20), (short)1);        // PCM
        BitConverter.TryWriteBytes(wave.AsSpan(22), (short)1);        // Channels
        BitConverter.TryWriteBytes(wave.AsSpan(24), SAMPLE_RATE);     // Sample rate
        BitConverter.TryWriteBytes(wave.AsSpan(28), SAMPLE_RATE * 2); // Bytes per second
        BitConverter.TryWriteBytes(wave.AsSpan(32), (short)2);        // Block align
        BitConverter.TryWriteBytes(wave.AsSpan(34), (short)16);       // Bits per sample
        WriteAscii(wave, 36, "data");
        BitConverter.TryWriteBytes(wave.AsSpan(40), dataLength);

        for(int i = 0; i < samples; i++) BitConverter.TryWriteBytes(wave.AsSpan(44 + i * 2), pcm[i]);

        if(!BitConverter.IsLittleEndian)
        {
            // WAVE is little endian, swap everything that is not a four character code
            Array.Reverse(wave, 4,  4);
            Array.Reverse(wave, 16, 4);
            Array.Reverse(wave, 20, 2);
            Array.Reverse(wave, 22, 2);
            Array.Reverse(wave, 24, 4);
            Array.Reverse(wave, 28, 4);
            Array.Reverse(wave, 32, 2);
            Array.Reverse(wave, 34, 2);
            Array.Reverse(wave, 40, 4);

            for(int i = 44; i < wave.Length; i += 2) Array.Reverse(wave, i, 2);
        }

        return wave;
    }

    /// <summary>Mixes a chord of bell-like tones with a fast attack and exponential decay</summary>
    /// <param name="pcm">Samples to mix into</param>
    /// <param name="start">First sample</param>
    /// <param name="length">Number of samples</param>
    /// <param name="frequencies">Frequencies of the notes of the chord, in Hz</param>
    /// <param name="decay">Time constant of the decay, in seconds</param>
    static void AddChord(short[] pcm, int start, int length, double[] frequencies, double decay)
    {
        const int attack    = SAMPLE_RATE / 200;
        const int release   = SAMPLE_RATE / 50;
        double    amplitude = 0.6 / frequencies.Length;

        for(int i = 0; i < length; i++)
        {
            double t        = (double)i / SAMPLE_RATE;
            double envelope = Math.Exp(-t / decay);

            if(i < attack) envelope *= (double)i / attack;

            if(i > length - release) envelope *= (double)(length - i) / release;

            double sample = 0;

            foreach(double frequency in frequencies)
            {
                sample += Math.Sin(2 * Math.PI * frequency     * t);
                sample += Math.Sin(2 * Math.PI * frequency * 2 * t) * 0.3;
            }

            pcm[start + i] = (short)Math.Clamp(sample * amplitude * envelope * short.MaxValue,
                                               short.MinValue,
                                               short.MaxValue);
        }
    }

    static void WriteAscii(byte[] buffer, int offset, string text)
    {
        for(int i = 0; i < text.Length; i++) buffer[offset + i] = (byte)text[i];
    }

    [LibraryImport("winmm.dll", EntryPoint = "PlaySoundW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PlaySound(byte[] sound, IntPtr module, uint flags);
}