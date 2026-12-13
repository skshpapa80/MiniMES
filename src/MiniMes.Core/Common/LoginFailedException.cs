namespace MiniMes.Core.Common;

/// <summary>로그인 실패. 아이디가 있는지, 잠겼는지 알 수 없도록 문구를 하나로 통일한다.</summary>
public sealed class LoginFailedException()
    : Exception("아이디나 비밀번호가 올바르지 않습니다. 5번 틀리면 5분 동안 로그인할 수 없습니다.");
