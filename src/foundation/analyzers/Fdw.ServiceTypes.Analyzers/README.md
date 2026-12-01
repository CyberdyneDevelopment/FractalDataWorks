# Fdw.ServiceTypes.Analyzers

Analyzers for ServiceTypeCollection declarations and their options.

Roslyn analyzers that enforce FDW conventions at compile time.

> **These rules do not ship.** This project is not packable and is not packed to `analyzers/dotnet/cs` by any package here, so the diagnostics below bind this repository only. Downstream consumers get the generated code, not the rules.

## Diagnostics

`FDW024` · `FDW025` · `FDW027` · `FDW044` · `FDW045` · `FDW060` · `FDW061` · `FDW062` · `FDW077` · `STC001` · `STC002` · `SVCTYPE001`

## Analyzers

| Type | Kind | Purpose |
|---|---|---|
| `AbstractMemberAnalyzer` | class | Analyzer that warns about abstract properties and fields in enhanced enum base classes. Suggests using… |
| `DomainAttachedAtStartAnalyzer` | class | FDW077 (FDW-8314): a service type, service type collection or endpoint collection that builds a domain configuration provider declares it with `AttachesAtStart<T>()`, so the collection builds it at start and a refused attach stops the host. A static helper is not checked; its callers declare. |
| `DuplicateLookupValueAnalyzer` | class | Analyzer that detects duplicate lookup values in enhanced enum ServiceTypes when AllowMultiple is not… |
| `DuplicateTypeOptionAnalyzer` | class | Analyzer that detects duplicate enum option names within the same collection. |
| `EndpointConstructorAllowlistAnalyzer` | class | FDW060 (FDW-4641 A): an endpoint constructor takes only ILogger, an interface named *Provider, or a cross-cutting type ([EndpointCrossCutting] or the `fdw_endpoint_cross_cutting_types` .editorconfig key). Ships disabled; a repository turns it on per folder. |
| `FactoryProviderInjectionAnalyzer` | class | Analyzer that keeps service factories PURE: a class implementing Fdw.Abstractions.IServiceFactory must… |
| `InstancePropertyAnalyzer` | class | Analyzer that detects and forbids the static Instance property pattern on TypeOption/ServiceType… |
| `MissingTypeOptionAnalyzer` | class | Analyzer that warns when a type inherits from a base type specified in a [TypeCollection] attribute but… |
| `RegistrationSurgeryAnalyzer` | class | FDW062 (FDW-4641 C): no `BuildServiceProvider`, no Remove/Replace/Clear/Insert on an `IServiceCollection`, no read of `ServiceDescriptor.Implementation*`, and no `Add*` extension on `IServiceCollection`/`IHostApplicationBuilder`. Ships disabled; a repository turns it on per folder. |
| `RuntimeServiceLocatorAnalyzer` | class | FDW061 (FDW-4641 B): no runtime service locator outside a hosted worker, a registration body (a method or lambda taking IHostApplicationBuilder, IServiceCollection or IHost), an `sp =>` lambda, or a member marked `[ServiceLocatorAllowed("reason")]`. Ships disabled; a repository turns it on per folder. |
| `ServiceProviderInjectionAnalyzer` | class | Analyzer that ensures a service-type-option service (a class implementing an IServiceOption-derived… |
| `ServiceServiceTypeCollectionAttributeAnalyzer` | class | Analyzer that ensures EnumCollection attribute has CollectionName specified and validates inheritance. |
| `TypeLookupNamingConflictAnalyzer` | class | Analyzer that detects when a [TypeLookup] attribute on a base type property will generate a method that… |
| `TypeOptionBaseAnalyzer` | class | Analyzer that enforces ITypeOption implementation on type option base classes. |
| `TypeOptionBaseConstructorAnalyzer` | class | Analyzer that enforces constructor-based patterns for enhanced enum base classes. |
| `TypeOptionConstructorAnalyzer` | class | Analyzer that ensures every cross-assembly [TypeOption]-tagged class has a public parameterless… |

## Installation

```bash
dotnet add package Fdw.ServiceTypes.Analyzers --prerelease
```

---

Part of **[FractalDataWorks](https://github.com/CyberdyneDevelopment/FractalDataWorks)** `1.0.0-rc.1`. Licensed under Apache-2.0.

<!-- generated from source at 4d75c3fab on 2026-08-04 by a script that is not kept; edit by hand, nothing regenerates it -->
