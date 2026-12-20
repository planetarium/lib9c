#nullable enable
namespace Lib9c.Tests.Action.ValidatorDelegation;

using System;
using System.Linq;
using Libplanet.Action.State;
using Libplanet.Crypto;
using Nekoyume.Action.ValidatorDelegation;
using Nekoyume.Model.State;
using Nekoyume.ValidatorDelegation;
using Xunit;

public class UpdateValidatorsTest : ValidatorDelegationTestBase
{
    [Fact]
    public void Serialization()
    {
        var action = new UpdateValidators();
        var plainValue = action.PlainValue;

        var deserialized = new UpdateValidators();
        deserialized.LoadPlainValue(plainValue);
    }

    [Fact(Skip ="Allow after Planetarium validator restriction")]
    public void Execute()
    {
        // Given
        const int length = 10;
        var world = World;
        var validatorKeys = CreateArray(length, _ => new PrivateKey());
        var validatorGolds = CreateArray(length, i => DelegationCurrency * Random.Shared.Next(1, length + 1));
        var height = 1L;
        var actionContext = new ActionContext { };
        world = EnsureToMintAssets(world, validatorKeys, validatorGolds, height++);
        world = EnsurePromotedValidators(world, validatorKeys, validatorGolds, height);

        // When
        var expectedRepository = new ValidatorRepository(world, actionContext);
        var expectedValidators = expectedRepository.GetValidatorList()
            .ActiveSet().OrderBy(item => item.OperatorAddress).ToList();
        actionContext = new ActionContext
        {
            BlockIndex = height,
            PreviousState = world,
            Signer = AdminKey.Address,
        };
        world = new UpdateValidators().Execute(actionContext);

        // Then
        var actualValidators = world.GetValidatorSet().Validators;
        Assert.Equal(expectedValidators.Count, actualValidators.Count);
        for (var i = 0; i < expectedValidators.Count; i++)
        {
            var expectedValidator = expectedValidators[i];
            var actualValidator = actualValidators[i];
            Assert.Equal(expectedValidator, actualValidator);
        }
    }

    [Fact]
    public void Execute_ExcludesTombstonedValidator()
    {
        // Given
        const int length = 10;
        var world = World;
        var validatorKeys = CreateArray(length, _ => new PrivateKey());
        var validatorGolds = CreateArray(length, i => DelegationCurrency * 100);
        var height = 1L;
        var validatorGold = DelegationCurrency * 100;
        var actionContext = new ActionContext { };
        world = EnsureToMintAssets(world, validatorKeys, validatorGolds, height++);
        world = EnsurePromotedValidators(world, validatorKeys, validatorGolds, height++);

        // When
        var expectedRepository = new ValidatorRepository(world, actionContext);
        var expectedValidators = expectedRepository.GetValidatorList()
            .ActiveSet().OrderBy(item => item.OperatorAddress).ToList();
        var updateValidators = new UpdateValidators();
        world = EnsureTombstonedValidator(world, validatorKeys[0], height);
        actionContext = new ActionContext
        {
            BlockIndex = height,
            PreviousState = world,
            Signer = AdminKey.Address,
        };
        world = updateValidators.Execute(actionContext);

        // Then
        var actualRepository = new ValidatorRepository(world, actionContext);
        var actualValidators = actualRepository.GetValidatorList()
            .ActiveSet().OrderBy(item => item.OperatorAddress).ToList();
        var tombstonedValidator = actualRepository.GetDelegatee(validatorKeys[0].Address);

        Assert.True(tombstonedValidator.Tombstoned);
        Assert.Equal(expectedValidators.Count - 1, actualValidators.Count);
        Assert.Contains(expectedValidators, v => v.PublicKey == validatorKeys[0].PublicKey);
        Assert.DoesNotContain(actualValidators, v => v.PublicKey == validatorKeys[0].PublicKey);
    }

    [Fact]
    public void Execute_EmptyActiveSet_DoesNotWriteEmptyValidatorSet()
    {
        // Given: an active validator that is the only one in the set.
        var world = World;
        var validatorKey = new PrivateKey();
        var validatorGold = DelegationCurrency * 100;
        var height = 1L;
        world = EnsureToMintAsset(world, validatorKey, validatorGold, height++);
        world = EnsurePromotedValidator(world, validatorKey, validatorGold, height++);
        world = new UpdateValidators().Execute(new ActionContext
        {
            BlockIndex = height++,
            PreviousState = world,
            Signer = AdminKey.Address,
        });
        Assert.True(new ValidatorRepository(world, new ActionContext())
            .GetDelegatee(validatorKey.Address).IsActive);
        Assert.Single(world.GetValidatorSet().Validators);

        // When: the validator leaves the list (the active set becomes empty).
        world = EnsureTombstonedValidator(world, validatorKey, height++);
        Assert.Empty(new ValidatorRepository(world, new ActionContext())
            .GetValidatorList().ActiveSet());
        var result = new UpdateValidators().Execute(new ActionContext
        {
            BlockIndex = height,
            PreviousState = world,
            Signer = AdminKey.Address,
        });

        // Then: nothing is written, so the chain keeps its validator set.
        Assert.Same(world, result);
        Assert.Equal(
            validatorKey.PublicKey,
            Assert.Single(result.GetValidatorSet().Validators).PublicKey);
    }
}
