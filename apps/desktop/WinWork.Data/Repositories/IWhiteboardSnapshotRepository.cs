using System.Collections.Generic;
using System.Threading.Tasks;
using WinWork.Models;

namespace WinWork.Data.Repositories;

public interface IWhiteboardSnapshotRepository
{
    Task<IReadOnlyList<WhiteboardSnapshot>> GetByLinkIdAsync(int linkId);
    Task<WhiteboardSnapshot> CreateAsync(WhiteboardSnapshot snapshot);
    Task DeleteAsync(int snapshotId);
}
