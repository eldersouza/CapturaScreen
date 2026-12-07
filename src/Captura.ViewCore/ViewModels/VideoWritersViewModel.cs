using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Captura.FFmpeg;
using Captura.SharpAvi;
using Captura.Video;

namespace Captura.ViewModels
{
    // ReSharper disable once ClassNeverInstantiated.Global
    public class VideoWritersViewModel : NotifyPropertyChanged
    {
        public class VideoContainerOption
        {
            public VideoContainerOption(string Name, string Extension)
            {
                this.Name = Name;
                this.Extension = Extension;
            }

            public string Name { get; }

            public string Extension { get; }

            public override string ToString() => Name;
        }

        public IReadOnlyList<IVideoWriterProvider> VideoWriterProviders { get; }
        readonly ObservableCollection<IVideoWriterItem> _videoWriters = new ObservableCollection<IVideoWriterItem>();
        public ReadOnlyObservableCollection<IVideoWriterItem> AvailableVideoWriters { get; }

        public IReadOnlyList<VideoContainerOption> AvailableContainers { get; } = new[]
        {
            new VideoContainerOption("AVI", ".avi"),
            new VideoContainerOption("MP4", ".mp4"),
            new VideoContainerOption("MKV", ".mkv")
        };

        public IEnumerable<IVideoConverter> AvailablePostWriters { get; }

        public VideoWritersViewModel(IEnumerable<IVideoWriterProvider> WriterProviders,
            IEnumerable<IVideoConverter> PostWriters,
            SharpAviWriterProvider SharpAviWriterProvider)
        {
            VideoWriterProviders = WriterProviders.ToList();

            AvailableVideoWriters = new ReadOnlyObservableCollection<IVideoWriterItem>(_videoWriters);

            AvailablePostWriters = PostWriters;
            SelectedPostWriter = PostWriters.FirstOrDefault();

            AvailableStepWriters = new IVideoWriterItem[]
            {
                new StepsVideoWriterItem(SharpAviWriterProvider.First()),
                new ImageFolderWriterItem()
            };

            SelectedStepsWriter = AvailableStepWriters[0];

            if (VideoWriterProviders.Count > 0)
                SelectedVideoWriterKind = VideoWriterProviders[0];

            SelectedVideoContainer = AvailableContainers.FirstOrDefault();
        }

        public void RefreshCodecs()
        {
            var lastVideoCodecName = SelectedVideoWriter?.ToString();

            _videoWriters.Clear();

            if (SelectedVideoWriterKind == null)
            {
                SelectedVideoWriter = null;
                return;
            }

            var items = SelectedVideoWriterKind.ToList();

            if (SelectedVideoWriterKind is FFmpegWriterProvider)
            {
                if (SelectedVideoContainer != null)
                {
                    items = items
                        .Where(M => string.Equals(M.Extension, SelectedVideoContainer.Extension, StringComparison.OrdinalIgnoreCase)
                            || string.Equals(M.ToString(), "Custom", StringComparison.OrdinalIgnoreCase)
                            || M.GetType().Name == "CustomFFmpegVideoCodec")
                        .ToList();
                }
            }

            foreach (var writerItem in items)
            {
                _videoWriters.Add(writerItem);
            }

            if (_videoWriters.Count == 0)
            {
                SelectedVideoWriter = null;
                return;
            }

            var matchingVideoCodec = AvailableVideoWriters.FirstOrDefault(M => M.ToString() == lastVideoCodecName);

            if (matchingVideoCodec != null)
            {
                SelectedVideoWriter = matchingVideoCodec;
                return;
            }

            SelectedVideoWriter = _videoWriters[0];
        }

        IVideoWriterProvider _writerKind;

        public IVideoWriterProvider SelectedVideoWriterKind
        {
            get => _writerKind;
            set
            {
                if (_writerKind == value)
                    return;

                if (value != null)
                    _writerKind = value;

                OnPropertyChanged();

                UpdateSelectedContainerFromCurrentWriter();
                RefreshCodecs();
            }
        }

        VideoContainerOption _selectedVideoContainer;

        public VideoContainerOption SelectedVideoContainer
        {
            get => _selectedVideoContainer;
            set
            {
                if (value == null)
                    return;

                if (_selectedVideoContainer == value)
                    return;

                _selectedVideoContainer = value;
                OnPropertyChanged();
                RefreshCodecs();
            }
        }

        void UpdateSelectedContainerFromCurrentWriter()
        {
            if (!(SelectedVideoWriterKind is FFmpegWriterProvider))
            {
                return;
            }

            var currentExtension = SelectedVideoWriter?.Extension;

            if (string.IsNullOrWhiteSpace(currentExtension))
            {
                var first = AvailableContainers.FirstOrDefault();
                _selectedVideoContainer = first;
                OnPropertyChanged(nameof(SelectedVideoContainer));
                return;
            }

            var matchingContainer = AvailableContainers.FirstOrDefault(M => string.Equals(M.Extension, currentExtension, StringComparison.OrdinalIgnoreCase));

            if (matchingContainer == null)
            {
                matchingContainer = AvailableContainers.FirstOrDefault(M => string.Equals(M.Extension, ".mp4", StringComparison.OrdinalIgnoreCase));
            }

            _selectedVideoContainer = matchingContainer ?? AvailableContainers.FirstOrDefault();
            OnPropertyChanged(nameof(SelectedVideoContainer));
        }

        IVideoWriterItem _writer;

        public IVideoWriterItem SelectedVideoWriter
        {
            get => _writer;
            set => Set(ref _writer, value ?? AvailableVideoWriters.FirstOrDefault());
        }

        IVideoConverter _postWriter;

        public IVideoConverter SelectedPostWriter
        {
            get => _postWriter;
            set => Set(ref _postWriter, value ?? AvailablePostWriters.FirstOrDefault());
        }

        public IReadOnlyList<IVideoWriterItem> AvailableStepWriters { get; }

        IVideoWriterItem _stepsWriter;

        public IVideoWriterItem SelectedStepsWriter
        {
            get => _stepsWriter;
            set => Set(ref _stepsWriter, value ?? AvailableStepWriters[0]);
        }

        public IEnumerable<RecorderMode> AvailableRecorderModes { get; } = Enum
            .GetValues(typeof(RecorderMode))
            .Cast<RecorderMode>();
    }
}