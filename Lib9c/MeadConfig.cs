using Lib9c;
using Libplanet.Crypto;
using Libplanet.Types.Assets;

namespace Nekoyume
{
    /// <summary>
    /// Settings for Mead, the gas currency, and its patron (gas sponsorship).
    /// </summary>
    public static class MeadConfig
    {
        /// <summary>
        /// The address of the Planetarium Mead patron, which sponsors the gas of approved
        /// pledges.
        /// </summary>
        public static readonly Address PatronAddress = new Address("0xc64c7cBf29BF062acC26024D5b9D1648E8f8D2e1");

        /// <summary>
        /// The Mead that <see cref="Action.RequestPledge"/> sends from the patron to the agent
        /// when the pledge is requested: 0.0001 Mead.
        /// </summary>
        /// <remarks>
        /// It only has to pay for the agent's <see cref="Action.ApprovePledge"/> transaction.
        /// The clients send it with a gas price of 0.00001 Mead and a gas limit of 1, and
        /// <see cref="Action.ValidatorDelegation.Mortgage"/> needs gas price × gas limit, so
        /// this is ten times that.  After the approval the Planetarium guild pays the gas.
        /// </remarks>
        public static readonly FungibleAssetValue RequestPledgeMead =
            FungibleAssetValue.FromRawValue(Currencies.Mead, 100_000_000_000_000);
    }
}
