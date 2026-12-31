# Logger Classes

Logger classes are static partial classes that group related log messages.

## Structure

From Reference Solution [`OrderLog.cs:1-48`](../samples/ReferenceSolution/concepts/03-message-logging/src/Reference.MessageLogging/Logging/OrderLog.cs#L1-L48):

```csharp
using System;
using Fdw.Abstractions;
using Fdw.MessageLogging;
using Microsoft.Extensions.Logging;

namespace Reference.MessageLogging.Logging;

/// <summary>
/// MessageLogging for order processing operations.
/// EventId range: 8000-8099
/// </summary>
public static partial class OrderLog<T>
{
    // =========================================================================
    // DEBUG: Detailed internal operations
    // =========================================================================

    /// <summary>
    /// Logs when order processing begins.
    /// </summary>
    [MessageLogging(
        EventId = 8001,
        Level = LogLevel.Debug,
        Message = "Starting order processing for order '{orderId}'")]
    public static partial IGenericMessage ProcessingStarted(
        ILogger<T> logger,
        string orderId);

    /// <summary>
    /// Logs when order validation completes.
    /// </summary>
    [MessageLogging(
        EventId = 8002,
        Level = LogLevel.Debug,
        Message = "Order '{orderId}' validation complete")]
    public static partial IGenericMessage ValidationComplete(
        ILogger<T> logger,
        string orderId);

    // ... additional methods organized by log level
}
```

## Key Requirements

1. **Static partial class, generic over its owner** - `OrderLog<T>`. `T` is the class that logs, written at each call: `OrderLog<OrderService>.OrderNotFound(_logger, id)`
2. **Logger parameter** - First parameter must be `ILogger<T>` of the class's own `T`, so a call with another class's logger does not compile (FDW087). The owner is a class, never `object` or an interface (FDW088)
3. **Return IGenericMessage** - Return type must be `IGenericMessage`
4. **Partial method** - Method must be declared partial

## Which Class Is the Owner

| Where the logger is held | Its type |
|---|---|
| A class's field, property or constructor parameter | `ILogger<TheClass>` |
| A base class | `ILogger<TheBase>`; it takes the logger of a derived class, and the lines keep the derived class's category |
| A static method that several classes call | a type parameter on the method: `Check<TOwner>(ILogger<TOwner> logger)` |
| An interface member, or a method that overrides one | `ILogger`; the class that logs writes `logger.ForOwner<TheStep>()` |
| A static class that logs for itself | the class whose work it does |

`ForOwner<T>()` gives a logger the type `ILogger<T>` and does not change its category.

## Naming Conventions

| Pattern | Example |
|---------|---------|
| Class | `{Domain}Log` or `{Domain}Logger` |
| Method (action) | `{Action}{Entity}` (e.g., `ProcessingStarted`) |
| Method (result) | `{Entity}{State}` (e.g., `OrderNotFound`) |
| Method (event) | `{Entity}{Event}` (e.g., `OrderCreated`) |

Note: The codebase uses both `*Log` and `*Logger` suffixes. The Reference Solution uses `OrderLog`.

## File Organization

From Reference Solution structure:

```
Reference.MessageLogging/
|-- Logging/
    |-- OrderLog.cs
```

From framework source (`Fdw.Services.Connections.Abstractions`):

```
Logging/
|-- ConnectionLogger.cs
```

## Next Steps

- [IGenericMessage](07-04-IGenericMessage.md) - Understanding the message interface
- [Result Integration](07-05-Result-Integration.md) - Using messages with Result
