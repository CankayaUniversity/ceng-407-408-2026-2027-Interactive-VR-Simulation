namespace WorkplaceStudio.Core
{
    // Encrypted per-user API key store; Read returns null when no key is stored.
    public interface ISecretStore
    {
        string Read(string provider);
        void Write(string provider, string key);
        void Delete(string provider);
    }
}
