# Artifact overhaul Christmas

![It is merged!](/img/artifact_overhaul_merged.gif)

I scarcely believe it but at long last merge request !78, "Overhaul artifacts", open since 2025-01-05 (almost two years!), which is itself the implementation of proposal #194, "Artifact overhaul", started 2024-11-09 (over two years!), has been actually merged into `main` and deployed to staging! Merry Christmas everyone!

There's a lot more work to do and lot more docs to write, but for now, here's a list of new features:

**Universal artifacts and shards**

- A shard is basically just a file of some kind (e.g., video, image, subtitles, blend, blob, etc.).
- An artifact is a logical unit representing some creation. It is now essentially a dictionary of named properties.
- Each artifact property is typed. It can be a scalar (e.g., string, number, date, etc.), a reference to a shard, or a reference to another artifact.
- A project is now a thin wrapper over an artifact.

**Blueprints**

- Blueprints are the new configurable validation layer. (Yes, I know it took four and a half years but at last it is here!)
- A blueprint can be attached to any project group, which causes the artifacts of its projects to be validated against the blueprint.
- Each blueprint is owned by an organization (or the system itself).
- Validation results are now persisted in the DB rather than recomputed on every request. This allows us to integrate more expensive validation (e.g., PIGEOnS).

**Type system**

- Each artifact property has a type. A type is specified as `mod:category/name`, where `mod` is a module (more on that later), category can be `scalar`, `requirement`, `diagnostic`, or `entity`, and name is the type's name.
- Each type can also be in array form. For example an array of localized strings would be `common:scalar/localized-string[]`.
- Scalars are the types of artifact properties.
- Diagnostics are the user-facing messages (typically errors) return by validation (and anything else for that matter).
- Requirements are attached to blueprint properties. They describe the rules that the properties must adhere to.
