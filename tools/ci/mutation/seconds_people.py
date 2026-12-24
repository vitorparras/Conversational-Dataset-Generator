"""The time the mutants of ``Core.Persistence.People`` took, from the logs of run
51413486279: the table `measured_cost` reads."""

from __future__ import annotations

PEOPLE: dict[str, dict[str, int | tuple[int, ...]]] = {
    "Core.Persistence/People/Credential.cs": {
        "class Credential": 20,
    },
    "Core.Persistence/People/PasswordDerivation.cs": {
        "static Credential Derive(": 26,
    },
    "Core.Persistence/People/PasswordResetLinks.cs": {
        "Task<IssuedLink> IssueAsync(": 77,
        "Task<PersonResult> DefiningAsync(": 61,
        "byte[]? Digest(": 53,
        "Task<long?> PersonOfAsync(": 51,
        "Task<PersonResult> DefineAsync(": 14,
    },
    "Core.Persistence/People/PasswordRule.cs": {
        "PersonResult? Judge(": 83,
        "FrozenSet<string> LoadCommon(": 23,
    },
    "Core.Persistence/People/PersonCredentials.cs": {
        "void Bind(": 179,
        "Task<long?> MakeAsync(": 44,
        "Task<T> WithoutRowAsync<T>(": 22,
        "Task<PasswordOutcome> CheckAsync(": 18,
        "Task<PersonResult> WriteFirstAsync(": 18,
        "Task<PersonResult> AddFirstAsync(": 11,
    },
    "Core.Persistence/People/PersonFunctions.cs": {
        "bool HoldsADomain(": 17,
        "string Arbitration": 15,
        "string Audit": 14,
        "string Evaluation": 13,
        "string Administration": 13,
        "string Curation": 11,
        "class PersonFunctions": 10,
    },
    "Core.Persistence/People/PersonQueries.cs": {
        "Task<PersonResult?> WriteChainedAsync(": 78,
        "Task<PersonResult?> CreateChainedAsync(": 49,
        "Task<long?> ScalarAsync(": 36,
        "class PersonQueries": 32,
    },
    "Core.Persistence/People/PersonRefusals.cs": {
        "PersonResult? InvalidName(": 160,
        "PersonResult? NotAccepted(": 45,
        "class PersonRefusals": 41,
    },
    "Core.Persistence/People/PersonRegistry.cs": {
        "Task<PersonResult> AddAsync(": 30,
        "Task<PersonResult> CreateAsync(": 26,
        "public PersonRegistry(": 13,
        "Task<PersonResult> RemoveAsync(": 11,
    },
    "Core.Persistence/People/SignInAttempts.cs": {
        "Task<CustodyResult> RecordAsync(": 12,
    },
}
