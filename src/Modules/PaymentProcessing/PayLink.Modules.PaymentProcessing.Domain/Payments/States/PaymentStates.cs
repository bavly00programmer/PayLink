namespace PayLink.Modules.PaymentProcessing.Domain.Payments.States;

public interface IPaymentState
{
    PaymentStatus Status { get; }

    IPaymentState HoldFunds() => throw new InvalidPaymentTransitionException(Status, nameof(HoldFunds));
    IPaymentState Reject() => throw new InvalidPaymentTransitionException(Status, nameof(Reject));
    IPaymentState SendToBiller() => throw new InvalidPaymentTransitionException(Status, nameof(SendToBiller));
    IPaymentState Complete() => throw new InvalidPaymentTransitionException(Status, nameof(Complete));
    IPaymentState Fail() => throw new InvalidPaymentTransitionException(Status, nameof(Fail));
    IPaymentState MarkUnknown() => throw new InvalidPaymentTransitionException(Status, nameof(MarkUnknown));
    IPaymentState Refund() => throw new InvalidPaymentTransitionException(Status, nameof(Refund));
}

public sealed class InitiatedState : IPaymentState
{
    public PaymentStatus Status => PaymentStatus.Initiated;
    public IPaymentState HoldFunds() => new FundsHeldState();
    public IPaymentState Reject() => new RejectedState();
}

public sealed class FundsHeldState : IPaymentState
{
    public PaymentStatus Status => PaymentStatus.FundsHeld;
    public IPaymentState SendToBiller() => new SentToBillerState();
}

public sealed class SentToBillerState : IPaymentState
{
    public PaymentStatus Status => PaymentStatus.SentToBiller;
    public IPaymentState Complete() => new CompletedState();
    public IPaymentState Fail() => new FailedState();
    public IPaymentState MarkUnknown() => new UnknownState();
}

public sealed class UnknownState : IPaymentState
{
    public PaymentStatus Status => PaymentStatus.Unknown;
    public IPaymentState Complete() => new CompletedState();
    public IPaymentState Fail() => new FailedState();
}

public sealed class FailedState : IPaymentState
{
    public PaymentStatus Status => PaymentStatus.Failed;
    public IPaymentState Refund() => new RefundedState();
}

public sealed class CompletedState : IPaymentState
{
    public PaymentStatus Status => PaymentStatus.Completed;
}

public sealed class RejectedState : IPaymentState
{
    public PaymentStatus Status => PaymentStatus.Rejected;
}

public sealed class RefundedState : IPaymentState
{
    public PaymentStatus Status => PaymentStatus.Refunded;
}