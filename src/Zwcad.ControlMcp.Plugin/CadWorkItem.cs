using System.Threading.Tasks;
using Zwcad.ControlMcp.Contracts;

namespace Zwcad.ControlMcp.Plugin;

internal sealed class CadWorkItem
{
    public CadWorkItem(CadRequest request)
    {
        Request = request;
    }

    public CadRequest Request { get; }

    public TaskCompletionSource<CadResponse> Completion { get; } =
        new TaskCompletionSource<CadResponse>(
            TaskCreationOptions.RunContinuationsAsynchronously);
}

