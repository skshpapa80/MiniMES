namespace MiniMes.Core.Common;

/// <summary>저장하려는 번호를 다른 단말이 먼저 사용했다.</summary>
public sealed class DuplicateKeyException(Exception inner)
    : Exception("같은 번호가 이미 등록되어 있습니다.", inner);
