using System.Collections.Generic;
using System.Threading.Tasks;

namespace Captura.Models
{
    public class EditorInfo
    {
        public string NomeAmigavel { get; set; }
        public string CaminhoExe { get; set; }
        public bool IsCustom { get; set; }

        public override string ToString() => NomeAmigavel;
    }

    public interface IImageEditorDetector
    {
        Task<IReadOnlyList<EditorInfo>> DetectAsync(IEnumerable<string> extensions);
        Task AddCustomEditorAsync(EditorInfo editor);
        Task ClearCacheAsync();
    }
}