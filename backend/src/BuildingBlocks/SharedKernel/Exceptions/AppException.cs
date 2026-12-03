using BuildingBlocks.SharedKernel.Errors;

namespace BuildingBlocks.SharedKernel.Exceptions;

public class AppException(ErrorCode error)
    : Exception(error.Message)
{
    public ErrorCode Error { get; } = error;
}

