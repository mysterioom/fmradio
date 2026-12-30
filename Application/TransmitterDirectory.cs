namespace Radio.Application;

public sealed record TransmitterSnapshot(DateOnly Published, DateOnly Retrieved, IReadOnlyList<Transmitter> Sites);

public interface ITransmitterDirectory
{
    TransmitterSnapshot Find(Fm frequency);
    Task Update(CancellationToken token);
}
