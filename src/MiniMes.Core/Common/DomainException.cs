namespace MiniMes.Core.Common;

/// <summary>비즈니스 규칙 위반 (예: 확정 전 작업지시 시작).</summary>
public sealed class DomainException(string message) : Exception(message);
