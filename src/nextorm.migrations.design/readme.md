# Nextorm — migration design-time API

[![NuGet](https://img.shields.io/nuget/v/nextorm.migrations.design?logo=nuget)](https://www.nuget.org/packages/nextorm.migrations.design)

`nextorm.migrations.design` carries the design-time contract for generating Nextorm schema
migrations: implement `IMigrationDesignTimeFactory` in your application, return your runtime
mapping options, models, and provider settings, and let the
[nextorm.migrations.tool](https://www.nuget.org/packages/nextorm.migrations.tool) generate the
next goose SQL file and schema snapshot pair. `MigrationModels.Discover` delegates to Core
`EntityMetadataModels.Discover`, sharing the model-scope contract with offline metadata
initialization.

Reference this package with `PrivateAssets=all` in the project that contains the factory, so it
stays a design-time-only dependency and never ships in the runtime application.
