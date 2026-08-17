namespace Domain.Dtos
{
    /// <summary>
    /// Tells the client whether to route the user to the PIN set-up screen. Read straight after
    /// registration, and again before anything that moves money.
    /// </summary>
    public class TransactionPinStatusDto
    {
        public bool HasTransactionPin { get; set; }

        public int PinLength { get; set; }
    }
}
