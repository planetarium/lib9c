# 액션

## TransferAsset - 송금

본인이 소유한 `FungibleAssetValue` 를 다른 주소로 넘기고 싶을 때 사용하는 액션입니다.

```typescript
import { TransferAsset, NCG, fav } from "@planetarium/lib9c";
import { Address } from "@planetarium/account";

const action = new TransferAsset({
  sender: Address.fromHex('0x491d9842ed8f1b5d291272cf9e7b66a7b7c90cda', true),
  recipient: Address.fromHex('0xfee0bfb15fb3fe521560cbdb308ece4457d13cfa', true),
  amount: fav(NCG, 2),
});
```

이더리움 WNCG 브릿지에 송금하여 이더리움 WNCG로 환전하고 싶다면 다음과 같이 액션을 만드세요. Odin 메인넷 네트워크에서만 유효합니다.

```typescript
import { TransferAsset, NCG, fav } from "@planetarium/lib9c";
import { Address } from "@planetarium/account";

const MY_ADDRESS = Address.fromHex('<YOUR ADDRESS>', true); // [!code warning] Replace with your address.
const ETHEREUM_BRIDGE_ADDRESS = Address.fromHex('0x9093dd96c4bb6b44a9e0a522e2de49641f146223', true);
const AMOUNT = '100.0'; // [!code warning] Replace with the amount you want to bridge.

const action = new TransferAsset({
  sender: MY_ADDRESS,
  recipient: ETHEREUM_BRIDGE_ADDRESS,
  amount: fav(NCG, AMOUNT),
});
```

## TransferAssets - 다중 송금

본인이 소유한 `FungibleAssetValue`들을 다른 여러 주소로 넘기고 싶을 때 사용하는 액션입니다. 아래 예제는 각 주소들에 2 NCG 씩 송금합니다.

```typescript
import { TransferAsses, NCG, fav } from "@planetarium/lib9c";
import { Address } from "@planetarium/account";

const sender = Address.fromHex('0x2cBaDf26574756119cF705289C33710F27443767');
const agentAddresses = [
  Address.fromHex("0xfee0bfb15fb3fe521560cbdb308ece4457d13cfa", true),
  Address.fromHex("0x491d9842ed8f1b5d291272cf9e7b66a7b7c90cda", true),
];
const recipients = agentAddresses.map((address) => [address, fav(NCG, 2)]);
const action = new TransferAssets({
  sender,
  recipients,
});
```

## DailyReward - Action Point 충전

```typescript
import { DailyReward } from "@planetarium/lib9c";
import { Address } from "@planetarium/account";

const action = new DailyReward({
  avatarAddress: Address.fromHex('0xDE3873DB166647Cc3538ef64EAA8A0cCFD51B9fE'),
});
```

## Stake - 스테이킹

몬스터 컬렉션(스테이킹)을 진행하고 싶을 때 사용하는 액션입니다. `amount` 만큼 NCG를 예치합니다. 구현 정의는 [NCIP-17]을 참조해주세요.

```typescript
import { Stake } from "@planetarium/lib9c";

const action = new Stake({
  amount: 100n,
});
```

## ClaimStakeReward - 스테이킹 보상 수령

몬스터 컬렉션(스테이킹) 보상을 수령하고 싶을 때 사용하는 액션입니다. `Stake` 액션으로 에치한 NCG에 맞는 보상을 수령합니다. 보상을 받을 `avatarAddress`를 필요로 합니다. 구현 정의는 [NCIP-17]을 참조해주세요.

```typescript
import { ClaimStakeReward } from "@planetarium/lib9c";
import { Address } from "@planetarium/account";

const action = new ClaimStakeReward({
  avatarAddress: Address.fromHex('0xDE3873DB166647Cc3538ef64EAA8A0cCFD51B9fE'),
});
```

## 액션 해석

`decodeAction` 은 직렬화된 액션(`{type_id, values}`)을 다시 액션 클래스로 바꿉니다. 사용자가 서명하려는 트랜잭션이 무엇을 하는지 보여 줄 때 씁니다. 일부러 엄격하게 동작합니다: 완전히 이해하지 못한 입력은 `ActionDecodeError` 로 거부하며, 이해한 것처럼 보여 주지 않습니다.

- `decodableTypeIds()` 가 돌려주는 `type_id` 만 해석합니다. 다른 액션이나 다른 버전은 거부합니다.
- 해석한 액션을 다시 인코딩한 결과가 입력과 정확히 같아야 합니다. 모르는 키, 남는 목록 원소, lib9c 가 다시 쓰게 될 값(정렬되지 않은 id, 중복, 정규형이 아닌 숫자)은 lib9c 가 받아들이는 경우에도 거부합니다.
- 액션 **바이트**가 있으면 바이트를 넘기세요. 바이트 단위로 비교하므로 Bencodex 값으로는 드러나지 않는 인코딩(텍스트 속 UTF-8 BOM, 앞자리 0, 잘못된 UTF-8)도 거부합니다. Bencodex 값을 넘기면 값으로만 비교합니다.

```typescript
import { ActionDecodeError, TransferAsset, decodeAction, isNcg } from "@planetarium/lib9c";

try {
  const action = decodeAction(actionBytes);
  if (action instanceof TransferAsset && isNcg(action.amount.currency)) {
    // 보내는 주소, 받는 주소, NCG 금액을 보여 줍니다.
  }
} catch (e) {
  if (!(e instanceof ActionDecodeError)) throw e;
  // 거부됨: 이해한 것처럼 보여 주지 않습니다.
}
```

통화 비교에는 `isNcg` / `isSameCurrency` 를 쓰세요. 티커가 같아도 minter 나 소수 자릿수가 다르면 다른 통화입니다.

[NCIP-17]: https://github.com/planetarium/NCIPs/blob/main/NCIP/ncip-17.md
