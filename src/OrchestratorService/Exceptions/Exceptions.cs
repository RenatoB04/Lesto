namespace OrchestratorService.Exceptions;

public sealed class InterpretationException(string message) : Exception(message);        // -> 400
public sealed class DependencyUnavailableException(string message) : Exception(message); // -> 503
