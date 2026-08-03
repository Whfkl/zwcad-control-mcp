using System.Threading.Tasks;
using System.Collections.Generic;
using Zwcad.ControlMcp.Contracts;

namespace Zwcad.ControlMcp.Plugin;

internal sealed class CadWorkItem
{
    public CadWorkItem(CadRequest request)
    {
        Request = request;
    }

    public CadRequest Request { get; }

    public IReadOnlyList<string>? CapturedPreselectionHandles { get; set; }

    public TaskCompletionSource<CadResponse> Completion { get; } =
        new TaskCompletionSource<CadResponse>(
            TaskCreationOptions.RunContinuationsAsynchronously);
}
