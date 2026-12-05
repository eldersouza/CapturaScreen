using System.Threading.Tasks;
using System.Windows.Media;
using Captura.Models;

namespace Captura.Windows.Services
{
    public interface IIconExtractor
    {
        ImageSource ExtractIcon(string path, int size = 16);
        Task<ImageSource> ExtractIconAsync(EditorInfo editor, int size = 16);
    }
}