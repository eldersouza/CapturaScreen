using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Captura.FFmpeg;
using Captura.FFmpeg.Models;
using Captura.FFmpeg.Services;
using Reactive.Bindings;

namespace Captura.ViewModels
{
    // ReSharper disable once ClassNeverInstantiated.Global
    public class FFmpegCodecsViewModel : NotifyPropertyChanged
    {
        public FFmpegSettings Settings { get; }
        public FFmpegParameters FFmpegParams { get; private set; }
        public bool HasValidationWarning { get; private set; }
        public string ValidationWarningMessage { get; private set; }

        private readonly Lazy<Task<FFmpegParameters>> _ffmpegParamsTask;

        readonly VideoWritersViewModel _videoWritersViewModel;

        public FFmpegCodecsViewModel(FFmpegSettings Settings, VideoWritersViewModel VideoWritersViewModel)
        {
            this.Settings = Settings;
            _videoWritersViewModel = VideoWritersViewModel;

            AddCustomCodecCommand = new ReactiveCommand()
                .WithSubscribe(() => AddCustomCodec());

            RemoveCustomCodecCommand = new ReactiveCommand<FFmpegCodecSettings>()
                .WithSubscribe(M =>
                {
                    Settings.CustomCodecs.Remove(M);
                    _videoWritersViewModel.RefreshCodecs();
                });

            _ffmpegParamsTask = new Lazy<Task<FFmpegParameters>>(() => FFmpegParametersCollector.GetParametersAsync());
        }

        async Task InitializeAsync()
        {
            FFmpegParams = await _ffmpegParamsTask.Value;
        }

        public async Task ValidateAndAddAsync()
        {
            await InitializeAsync();
            
            // Validate custom codec arguments
            foreach (var customCodec in Settings.CustomCodecs.ToList())
            {
                var validationResult = await ValidateCustomCodecAsync(customCodec);
                if (!validationResult.IsValid)
                {
                    HasValidationWarning = true;
                    ValidationWarningMessage = validationResult.Message;
                    return;
                }
            }

            // Add the new custom codec if validation passes
            AddCustomCodec();
        }

        void AddCustomCodec()
        {
            Settings.CustomCodecs.Add(new FFmpegCodecSettings());
            _videoWritersViewModel.RefreshCodecs();
        }

        /// <summary>
        /// Validates the arguments of a custom codec. Called when the user leaves the Args field.
        /// </summary>
        public async void ValidateCustomCodecArgs(FFmpegCodecSettings codec)
        {
            if (codec == null) return;

            await InitializeAsync();
            var result = await ValidateCustomCodecAsync(codec);
            
            if (!result.IsValid)
            {
                HasValidationWarning = true;
                ValidationWarningMessage = result.Message;
            }
            else
            {
                ClearValidationWarning();
            }
        }

        async Task<(bool IsValid, string Message)> ValidateCustomCodecAsync(FFmpegCodecSettings customCodec)
        {
            if (FFmpegParams == null)
                return (true, null);

            var args = customCodec.Args ?? string.Empty;
            if (string.IsNullOrWhiteSpace(args))
                return (true, null);

            // Find which encoder(s) this parameter belongs to
            var matchingCodec = await FindMatchingCodecAsync(args);

            if (matchingCodec == null)
                return (true, null); // Parameter not found in any known encoder, let it through

            // Check if the required hardware is available
            var isAvailable = await IsHardwareAvailableAsync(matchingCodec.HardwareType, matchingCodec.Name);
            
            if (!isAvailable)
            {
                return (false, 
                    $"The parameter {matchingCodec.Name} is incompatible with the current computer, " +
                    $"as it does not have {matchingCodec.HardwareType} hardware.");
            }

            return (true, null);
        }

        async Task<MatchingCodecResult> FindMatchingCodecAsync(string args)
        {
            if (FFmpegParams?.HardwareParameters == null)
                return null;

            foreach (var hardware in FFmpegParams.HardwareParameters)
            {
                foreach (var encoder in hardware.Encoders)
                {
                    // Check if any parameter in args matches this encoder
                    if (encoder.Parameters != null)
                    {
                        foreach (var param in encoder.Parameters)
                        {
                            if (args.IndexOf(param, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                return new MatchingCodecResult
                                {
                                    HardwareType = hardware.HardwareType,
                                    Name = encoder.Name
                                };
                            }
                        }
                    }
                }
            }

            return null;
        }

        async Task<bool> IsHardwareAvailableAsync(string hardwareType, string encoderName)
        {
            if (hardwareType == "CPU")
                return true; // CPU encoders are always available

            var cache = await new FFmpeg.GpuEncoderDetector().GetCacheAsync();

            return cache?.AvailableEncoders?.Contains(encoderName) ?? false;
        }

        public ICommand AddCustomCodecCommand { get; }

        public ICommand RemoveCustomCodecCommand { get; }

        public IEnumerable<string> AudioCodecNames => FFmpegAudioItem.Items.Select(M => M.Name);

        public void ClearValidationWarning()
        {
            HasValidationWarning = false;
            ValidationWarningMessage = null;
        }

        public ICommand CloseWarningCommand { get; } = new RelayCommand(() => { });
    }

    public class MatchingCodecResult
    {
        public string HardwareType { get; set; }
        public string Name { get; set; }
    }

    public class RelayCommand : ICommand
    {
        private readonly Action _execute;

#pragma warning disable CS0067
        public event EventHandler CanExecuteChanged;
#pragma warning restore CS0067

        public RelayCommand(Action execute)
        {
            _execute = execute;
        }

        public bool CanExecute(object parameter) => true;
        public void Execute(object parameter) => _execute();
    }
}