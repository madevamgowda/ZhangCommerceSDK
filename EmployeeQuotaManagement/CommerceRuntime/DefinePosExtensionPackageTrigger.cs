namespace GHZ.EmployeeQuotaManagement.CommerceRuntime
{
    using System.Collections.Generic;
    using System;
    using Microsoft.Dynamics.Commerce.Runtime;
    using Microsoft.Dynamics.Commerce.Runtime.DataModel;
    using Microsoft.Dynamics.Commerce.Runtime.Messages;

    /// <summary>
    /// Registers the GHZ.EmployeeQuotaManagement POS extension package with the CRT.
    /// This tells the Scale Unit to serve the Pos project's compiled assets to Store Commerce.
    ///
    /// TRAINING NOTES FOR F&amp;O DEVELOPERS:
    ///   - Every POS extension package must be registered via this trigger pattern.
    ///   - The Name must exactly match the "name" field in the Pos project's manifest.json.
    ///   - The Publisher must match "publisher" in manifest.json.
    ///   - Without this registration, the Scale Unit will not serve the POS extension
    ///     assets and the button/operation will never appear in Store Commerce.
    /// </summary>
    public class DefinePosExtensionPackageTrigger : IRequestTrigger
    {
        public IEnumerable<Type> SupportedRequestTypes =>
            new[] { typeof(GetExtensionPackageDefinitionsRequest) };

        public void OnExecuted(Request request, Response response)
        {
            var getExtensionsResponse = (GetExtensionPackageDefinitionsResponse)response;

            var packageDefinition = new ExtensionPackageDefinition
            {
                Name      = "GHZ.EmployeeQuotaManagement",
                Publisher = "GHZ",
                IsEnabled = true
            };

            getExtensionsResponse.ExtensionPackageDefinitions.Add(packageDefinition);
        }

        public void OnExecuting(Request request) { }
    }
}
