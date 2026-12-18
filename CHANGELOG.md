# Changelog

## [2.8.1](https://github.com/atc-net/atc-rest-client/compare/v2.8.0...v2.8.1) (2026-12-18)


### Bug fixes

* **response:** judge the answer to a HEAD by its media type ([6b62a01](https://github.com/atc-net/atc-rest-client/commit/6b62a0128a01e77a1abab2b85a926fb45ed91b02))

## [2.8.0](https://github.com/atc-net/atc-rest-client/compare/v2.7.0...v2.8.0) (2026-12-17)


### New features

* **response:** fail a success that does not answer the request ([318f80a](https://github.com/atc-net/atc-rest-client/commit/318f80a0e984a3d8d00ae18c21e3c1f3b65f0188))

## [2.7.0](https://github.com/atc-net/atc-rest-client/compare/v2.6.0...v2.7.0) (2026-10-22)


### New features

* **builder:** send a stream of records as the request body - WithStreamedBody writes JSON Lines or a JSON Text Sequence record by record, chunked, flushed when the source waits, and refuses a second send ([36c31b8](https://github.com/atc-net/atc-rest-client/commit/36c31b88f78a44d817208b62a8c139f5d72ed8d1))


### Upgrades

* **deps:** bump the netstandard2.0 test reference to Microsoft.Bcl.AsyncInterfaces 10.0.13 ([93a5aa7](https://github.com/atc-net/atc-rest-client/commit/93a5aa70000f8c39d08c24cdd72751c9939fdc3b))
* **deps:** the showcase sample on Microsoft.AspNetCore.Components.WebAssembly.Server 10.0.13 and Aspire 13.6.3 - the solution restore failed on NU1903 and NU1902 (MessagePack 2.5.302 through Aspire) ([f77cdbb](https://github.com/atc-net/atc-rest-client/commit/f77cdbbb0b763cff0f505d28c225d31e69534ecf))


### Bug fixes

* **response:** a declared text body that is empty or only whitespace is that text, not no content ([48f0d4f](https://github.com/atc-net/atc-rest-client/commit/48f0d4f34b2b5f08b0ab3e4b008ba538a1e757d7))

## [2.6.0](https://github.com/atc-net/atc-rest-client/compare/v2.5.0...v2.6.0) (2026-10-13)


### New features

* **streaming:** read a server-sent events stream outside the builder with its last event id ([2ac4467](https://github.com/atc-net/atc-rest-client/commit/2ac446775150525bf9a994e86f032fc407122ae2))

## [2.5.0](https://github.com/atc-net/atc-rest-client/compare/v2.4.0...v2.5.0) (2026-10-13)


### New features

* **builder:** register a default error response without a type ([9a6775a](https://github.com/atc-net/atc-rest-client/commit/9a6775af5c1a62be809261312e40457e496fff81))
* **streaming:** hand out the id, name and retry of server-sent events ([a8dda51](https://github.com/atc-net/atc-rest-client/commit/a8dda51b3c802449aeccd240f5c7c4e253b9b0e0))

## [2.4.0](https://github.com/atc-net/atc-rest-client/compare/v2.3.0...v2.4.0) (2026-10-13)


### New features

* **builder:** add typed errors, headers and a result factory to streaming responses ([8b13361](https://github.com/atc-net/atc-rest-client/commit/8b133611a3c6ae348328af08394dd55fd84128fb))
* **builder:** limit how much of an error response body is read ([074f2ea](https://github.com/atc-net/atc-rest-client/commit/074f2ea0d27a306ce404fbc62c789b6aabe47a1c))
* **builder:** read JSON Lines, JSON sequence, server-sent events and multipart streams ([66a1e1e](https://github.com/atc-net/atc-rest-client/commit/66a1e1ef5dff97c3d44cc2845f1d5efff7184a93))
* **builder:** register a default error response and a response per media type ([2c59972](https://github.com/atc-net/atc-rest-client/commit/2c59972cbe1bc5320012d237bb98e7582e15e98e))


### Bug fixes

* **builder:** look up response headers without regard to casing ([a7380ea](https://github.com/atc-net/atc-rest-client/commit/a7380ea343b3a845a627dc293d166a65166d2bfc))
* **builder:** read a streamed JSON array response without content as no items ([1e3c540](https://github.com/atc-net/atc-rest-client/commit/1e3c540d4f0233ac9c3b53cb20309a758d9afa81))

## [2.3.0](https://github.com/atc-net/atc-rest-client/compare/v2.2.0...v2.3.0) (2026-10-10)


### New features

* **builder:** add WithFormField with a content type and WithFormJsonField ([9aaf23d](https://github.com/atc-net/atc-rest-client/commit/9aaf23def223c0fb6c68a174afb5f9ec31a1c3e6))

## [2.2.0](https://github.com/atc-net/atc-rest-client/compare/v2.1.0...v2.2.0) (2026-10-09)


### New features

* **builder:** add WithBody with a content type and URL-encoded form fields ([a10c01f](https://github.com/atc-net/atc-rest-client/commit/a10c01fed15ca316ba4651ca6b828e91db21875d))
* **builder:** add WithUrlEncodedForm, which also sends an empty form ([2cfc41f](https://github.com/atc-net/atc-rest-client/commit/2cfc41f276edfac09e373add4764a7f7985244a9))
* **builder:** send a Stream passed to WithBody as a binary body ([f65ad92](https://github.com/atc-net/atc-rest-client/commit/f65ad92f26dec3ae4577436b9ef8228cffcca46a))
* make the library trim- and Native AOT-ready ([89f5dc1](https://github.com/atc-net/atc-rest-client/commit/89f5dc120025d3b4de83fd7f2d5579a7a3d5c1d2))
* **options:** add composable ConfigureAtcRestClientJsonOptions ([0923ed8](https://github.com/atc-net/atc-rest-client/commit/0923ed8a0ebe812d464dc108f76dc4e2d10051ab))


### Bug fixes

* **builder:** escape query parameter keys ([15dabac](https://github.com/atc-net/atc-rest-client/commit/15dabacd1827ed9df7689d722df1007994ddcfcb))
* **builder:** format parameter values independently of the culture ([0ea5874](https://github.com/atc-net/atc-rest-client/commit/0ea5874ef65230070d4793c0ebedb1c1a962d076))
* **builder:** forward the cancellation token when reading response content ([78e43f3](https://github.com/atc-net/atc-rest-client/commit/78e43f336fd59f5104bdf96235a636e5439435ce))
* **builder:** send every repeated multipart form field ([5b1abed](https://github.com/atc-net/atc-rest-client/commit/5b1abed7905661827043b0e6411efd9cc52fe082))
* **builder:** write bool parameter values as true and false ([e31d46e](https://github.com/atc-net/atc-rest-client/commit/e31d46ee52df3cefca2d0ca0718e363c291354d5))

## [2.1.0](https://github.com/atc-net/atc-rest-client/compare/v2.0.36...v2.1.0) (2026-09-30)


### New features

* **builder:** typed error content, error metadata and filename* for binary responses ([2d3abae](https://github.com/atc-net/atc-rest-client/commit/2d3abae45d84de7270dd1f19f0585576addd7c62))


### Bug fixes

* **builder:** read error response body as string for non-text media types ([1f704fb](https://github.com/atc-net/atc-rest-client/commit/1f704fb450bf02064717dff322587de3604ac306))
