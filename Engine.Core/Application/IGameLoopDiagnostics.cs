namespace Engine.Core.Application;

public interface IGameLoopDiagnostics
{
    GameLoopStatistics LastUpdateStatistics { get; }
}