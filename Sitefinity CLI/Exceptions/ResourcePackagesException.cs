using System;

namespace Sitefinity_CLI.Exceptions
{
    internal class ResourcePackagesException : ApplicationException
    {
        public ResourcePackagesException(string message) : base(message)
        {
        }

        public ResourcePackagesException(string message, Exception innerException) : base(message, innerException)
        {
        }
    }
}
