namespace Scheduly.BuildingBlocks.Application;

public sealed record Failure(string Code, string Detail);

public readonly struct Result
{
    private Result(Failure? failure) => Failure = failure;

    public bool IsSuccess => Failure is null;

    public Failure? Failure { get; }

    public static Result Success() => new(null);

    public static Result Fail(string code, string detail) => new(new Failure(code, detail));
}

public readonly struct Result<T>
    where T : notnull
{
    private Result(T? value, Failure? failure)
    {
        Value = value;
        Failure = failure;
    }

    public bool IsSuccess => Failure is null;

    public T? Value { get; }

    public Failure? Failure { get; }

    public static Result<T> Success(T value) => new(value, null);

    public static Result<T> Fail(string code, string detail) => new(default, new Failure(code, detail));
}
