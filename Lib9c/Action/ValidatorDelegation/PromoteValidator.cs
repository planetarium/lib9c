using System;
using System.Numerics;
using Bencodex.Types;
using Libplanet.Action.State;
using Libplanet.Action;
using Libplanet.Crypto;
using Libplanet.Types.Assets;
using Nekoyume.Module.ValidatorDelegation;
using Nekoyume.ValidatorDelegation;
using Nekoyume.Model.Guild;
using Nekoyume.Module.Guild;

namespace Nekoyume.Action.ValidatorDelegation
{
    [ActionType(TypeIdentifier)]
    public sealed class PromoteValidator : ActionBase
    {
        public const string TypeIdentifier = "promote_validator";

        public PromoteValidator() { }

        public PromoteValidator(PublicKey publicKey, FungibleAssetValue fav)
            : this(publicKey, fav, ValidatorDelegatee.DefaultCommissionPercentage)
        {
        }

        public PromoteValidator(PublicKey publicKey, FungibleAssetValue fav, BigInteger commissionPercentage)
        {
            PublicKey = publicKey;
            FAV = fav;
            CommissionPercentage = commissionPercentage;
        }

        public PublicKey PublicKey { get; private set; }

        public FungibleAssetValue FAV { get; private set; }

        public BigInteger CommissionPercentage { get; private set; }

        public override IValue PlainValue => Dictionary.Empty
            .Add("type_id", TypeIdentifier)
            .Add("values", List.Empty
                .Add(PublicKey.Format(true))
                .Add(FAV.Serialize())
                .Add(CommissionPercentage));

        public override void LoadPlainValue(IValue plainValue)
        {
            var root = (Dictionary)plainValue;
            if (plainValue is not Dictionary ||
                !root.TryGetValue((Text)"values", out var rawValues) ||
                rawValues is not List values)
            {
                throw new InvalidCastException();
            }

            PublicKey = new PublicKey(((Binary)values[0]).ByteArray);
            FAV = new FungibleAssetValue(values[1]);
            CommissionPercentage = (Integer)values[2];
        }

        // TODO: Remove this with ExecutePublic when to deliver features to users.
        public override IWorld Execute(IActionContext context)
        {
            // The consensus key rotation hard fork: no new validator while (and after) it is in
            // effect: with the table, or (a later release without the table) on a chain whose
            // rotation summary is written.  The mainnet planets have one validator each, and the
            // leaked patch operator key could otherwise mint guild gold and promote a validator
            // that outweighs the rotated one.  This also refuses every legitimate promotion on
            // such a chain until a later release changes it.  With neither, nothing changes.
            if (ConsensusKeyRotation.Entries.Count > 0
                || context.PreviousState.GetSummary().Count > 0)
            {
                throw new InvalidOperationException(
                    "No validator can be promoted during the consensus key rotation hard fork.");
            }

            var world = ExecutePublic(context);
            // if (context.Signer != ValidatorConfig.PlanetariumValidatorAddress)
            // {
            //     throw new InvalidOperationException(
            //         $"This action is not allowed for {context.Signer}.");
            // }

            return world;
        }

        public IWorld ExecutePublic(IActionContext context)
        {
            GasTracer.UseGas(1);

            // A rotated operator address or a new consensus address cannot act as an operator.
            context.PreviousState.ThrowIfValidatorKeyRotationAddress(context.Signer);

            var world = context.PreviousState;

            if (!PublicKey.Address.Equals(context.Signer))
            {
                throw new ArgumentException("The public key does not match the signer.");
            }

            var repository = new ValidatorRepository(world, context);
            var validatorDelegatee = repository.CreateDelegatee(PublicKey, CommissionPercentage);
            var validatorDelegator = repository.GetDelegator(context.Signer);
            validatorDelegatee.Bond(validatorDelegator, FAV, context.BlockIndex);

            var guildRepository = new GuildRepository(repository);
            var guildDelegatee = guildRepository.CreateDelegatee(context.Signer);
            var guildDelegator = guildRepository.GetDelegator(context.Signer);
            guildDelegator.Delegate(guildDelegatee, FAV, context.BlockIndex);

            return guildRepository.World;
        }
    }
}
