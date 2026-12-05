using System.Collections.Generic;
using System.Threading.Tasks;

namespace Captura.Models
{
    public class EditorInfo
    {
        public string FriendlyName { get; set; }
        public string ExePath { get; set; }
        public bool IsCustom { get; set; }
        public bool IsUwp { get; set; }
        public string Aumid { get; set; }
        public string PackageFamilyName { get; set; }
        
        /// <summary>
        /// Icon displayed in the dropdown. Set by the caller. Null for UWP apps or if extraction fails.
        /// Not serialized to JSON - extracted on demand in the ViewModel.
        /// </summary>
        public object Icon { get; set; }

        public override string ToString() => FriendlyName;
    }

    public interface IImageEditorDetector
    {
        Task<IReadOnlyList<EditorInfo>> DetectAsync(IEnumerable<string> extensions);
        Task<IReadOnlyList<EditorInfo>> LoadFromCacheAsync();
        Task AddCustomEditorAsync(EditorInfo editor);
        Task ClearCacheAsync();
    }
}