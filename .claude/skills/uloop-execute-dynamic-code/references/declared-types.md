# Types Declared In A Snippet

```csharp
return new List<int> { 3, 1, 2 }.Largest();

static class ListExtensions
{
    public static T Largest<T>(this List<T> items) where T : System.IComparable<T>
    {
        items.Sort();
        return items[items.Count - 1];
    }
}
```

- Types can stand before, between, or after the statements. Attributes, modifiers, generics, base types, nested types, `partial`, and extension methods work. Leave out `private` and `protected` on the outer type: C# does not allow them there.
- `CompilationErrors` and stack traces name the lines of your snippet, also inside a declared type.
- A declared type cannot see the snippet's local variables, `parameters`, or `ct`. Pass them to a constructor or a method.
- A declared type hides a type of the same name from a `using` directive.
- Positional records, `record struct`, and `init` accessors work next to statements.
- The body of a snippet is asynchronous, so a `ref struct` cannot be kept in a local variable. Use it within one expression or inside a method of a declared type.
- `unsafe` needs "Allow 'unsafe' code" in the Player settings.

## Every snippet has its own types

- A different snippet that declares the same type again gets another type with the same name: `GetComponent<Probe>()` does not find a `Probe` that an earlier snippet added, and a cast fails. Do all the work with the type in one snippet, or find the object by name and reach the component through `GetComponents<Component>()` and reflection.
- Repeating the same snippet can reuse the compiled types, so static fields may keep their values from the previous run. Set them at the start of the snippet if that matters.

## MonoBehaviour and ScriptableObject

`AddComponent<T>()`, `Instantiate`, and `ScriptableObject.CreateInstance<T>()` work with declared types, and Unity calls `Awake`, `Update`, and the other messages as usual, in Play Mode too.

They live in memory only, because no script file belongs to them:

- A saved prefab loses the component, and a saved asset has no script (`m_Script: {fileID: 0}`). Create a script file in the project for anything that must be saved.
- After a domain reload, for example a compile, the component is a missing script. Destroy the object when you are done.

## A full class instead

A snippet with only type declarations, and no statements, is compiled as it is. It then needs a class with a public instance method `Execute()` or `ExecuteAsync()` as the entry point; a namespace is allowed there.
