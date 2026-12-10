# Claims Management Platform

A .NET 10 and Angular claims-management platform for claimants and claims officers.

## Overview

## Prerequisites

## Run

## Test

## Docs

## Azure Service Bus (optional transport)

Default is the in-memory transport. To use Service Bus: `docker compose up -d`, then
`dotnet run --project backend/src/Claims.Api --environment ServiceBus` (topic `claim-events`, subscriptions `triage` and `notifications`, defined in `servicebus-emulator/Config.json`).
For a real namespace set `Messaging__ServiceBus__ConnectionString` (env var or user-secrets; never commit it) and create the same entities.

**Status: the Service Bus path is compiled and unit-tested but not run end-to-end** (no Docker or Azure namespace was available). Validate `servicebus-emulator/Config.json` against the current emulator docs before the first run.
