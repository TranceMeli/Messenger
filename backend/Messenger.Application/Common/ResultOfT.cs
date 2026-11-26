namespace Messenger.Application.Common;

public sealed class Result<T> : Result
{
    private readonly T? _value;

    private Result(T? value, bool success, Error? error) : base(success, error) => _value = value;

    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException("Ein fehlgeschlagenes Ergebnis hat keinen Wert.");

    public static Result<T> Success(T value) => new(value, true, null);
    public new static Result<T> Failure(Error error) => new(default, false, error);

    public static implicit operator Result<T>(Error error) => Failure(error);
    public static implicit operator Result<T>(T value) => Success(value);
}
