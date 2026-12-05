using System.Collections.Generic;
using System.Threading.Tasks;

namespace Captura.Windows.Services
{
    public interface IMruOrderProvider
    {
        Task<List<string>> GetMruOrderAsync(IEnumerable<string> extensions);
    }
}